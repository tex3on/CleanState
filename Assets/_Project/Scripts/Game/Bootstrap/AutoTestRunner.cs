using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using GS.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// Scripted play-through for Claude Code (see Tools/autotest/README in CLAUDE.md, "How to test").
    /// Active ONLY when the command line contains "-autotest &lt;script.json&gt;"; with no such argument this class does nothing.
    /// Optional: "-autotest-out &lt;dir&gt;" (default Tools/autotest/out/&lt;timestamp&gt; under the project root).
    /// It runs the step list of the script, writes report.json, screenshots (PNG, taken after rendering so IMGUI is included)
    /// and a log copy into the output folder, and quits with exit code 0 (everything OK) or 1 (any failed step/assert,
    /// any Debug.LogError / exception, timeout).
    ///
    /// Script format (JSON): { "name": "...", "timeout": 600, "stop_on_fail": false, "steps": [ { "op": "...", ... } ] }
    /// Tile references ("tile", "from", "to"): a tile index, a region id ("lab_01" = its city tile) or a country tag ("LAB" = its capital).
    /// Country references: a tag ("LAB") or an index.
    ///   start_game{country}                  choose the country and enter the game (like "Play as")
    ///   wait_days{n, timeout?}               simulate exactly n days at the speed of set_speed, then pause
    ///   set_speed{n}                         speed (1..5) used by the following wait_days; the game stays paused between waits
    ///   click_tile{tile, shift?, ///   open_panel{name, tab?, country?}     government|research|diplomacy|economy|army|fronts|none|main_menu|settings|help|pick_country|map_political|map_terrain|map_regions|map_supply|map_resources
    ///                                        tab: government overview|focus|laws, diplomacy relations|wars|alliances, economy queue|regions, army divisions|armies
    ///                                        (old names focus, laws, queue, divisions still work); the slide-out is skipped so screenshots are stable
    ///   hover{selected:true}                 hover over the first selected division
    ///   hover{tile}                          hover over a map tile (shows the tooltip of the divisions there)
    ///   hover{x, y}                          pretend the mouse is at (x, y) of the 900-unit-high HUD canvas (16:9 = 1600 wide) so the tooltip under it shows; no x/y = release
    ///                                        (tooltips: top bar chips, side buttons, Fronts columns, disabled tabs)?}     left click on a tile (selects it and the player's units there); the camera follows unless focus=false
    ///   select_units{ids? | tile? | region? | all? | clear?, add?}
    ///   command{type, args, expect?}         any ICommand by class name ("DeclareWar" or "DeclareWarCommand"); args are its public fields;
    ///                                        CountryIndex defaults to the player; "UnitIds":"selected" = the current selection;
    ///                                        the returned error key is recorded ("expect" = a key you expect, which is then not an error)
    ///   open_panel{name, country?}           research|focus|diplomacy|laws|queue|divisions|fronts|none|main_menu|settings|help|pick_country|map_political|map_terrain|map_regions|map_supply|map_resources
    ///   box_select{from, to, shift?}         like dragging a rectangle between two tiles (the mouse drag calls the same GameRoot.BoxSelect)
    ///   ui{action, ...}                      HUD action by name = what the button does: form_army{name?} | select_army{name} | assign_general{commander? | index?} | general_list{open}
    ///                                        | standing_front{country} | auto_cover{on} (toast + borders light up 2 s) | front_pick (Create front / F: border picking mode) | pick_hover{tile} (mouse on that tile: its stretch lights up; no tile = release) | pick_click{tile, end_tile?, shift?} (click, or drag to end_tile) | pick_cancel | flash_borders{seconds?} | army_mode{mode:hold|attack} | direction_mode{index,mode} | train | reinforce | supply_overlay{on} | form_army_popup; "expect_fail":true accepts a refusal
    ///                                        | toast{text, seconds?} | language{lang:en|ru}
    ///                                        | deal_open{war?} (the peace deal screen of the player's war) | deal_pick{region, on?} | deal_accept | deal_white | deal_close
    ///   camera{tile?, size?}                 move / zoom the camera
    ///   debug{what, ...}                     test scaffolding (changes the state directly, never used by the game): occupy_region{country, region} (every tile of the region goes to the country, as if conquered)
    ///                                        | war_score{country, points} (adds war score to the side of the country in its first war)
    ///                                        | transfer_regions{country, from, count} (border regions of `from` pass to `country`) | scar_counters{country, count} (battle / front counters on border tiles)
    ///                                        | spawn_deep{country, enemy, depth?=3, org?=0 (fraction of the maximum)}
    ///                                        = a division of `country` standing `depth` tiles inside the land of `enemy`, selected, camera on it (its tile is remembered for the assert debug_tile_held_by)
    ///   screenshot{name}                     PNG of the screen (paused, camera settled)
    ///   assert{what, ...}                    region_owner{region,owner} | war_count{min?,max?} | selected_home | debug_tile_held_by{country} | selected_units{min,max} | army_count{min} | front_given | army_on_front{min} | supply_points{min} | order_warning{min?,max?} (tiles marked by the no-supply order warning) | toast_text{contains} | no_command_errors | no_exceptions | country_alive{id} | tile_owner{tile,owner} | units_count{country,min,max?} | days_elapsed{min}
    ///   start_game{country, mode?}           mode "cycles" = a Cycles game (the Great Coming at tension 100)
    ///   ui{action: cycle_continue | cycle_pick{index|card} | cycle_replace{index|card} | cycle_back | legacy_fill{cards[]}}   the cycle pages (GameHud.Cycle.cs)
    ///   assert{what: cycle_stage{stage} | cycle_number{n} | legacy_count{min,max} | minute_hand{visible}}
    ///   log{text}                            a line in the report and the log
    /// </summary>
    public sealed class AutoTestRunner : MonoBehaviour
    {
        const string ArgScript = "-autotest", ArgOut = "-autotest-out";
        /// <summary>An autotest is running (GameRoot then skips the intro unless the script has "intro": true).</summary>
        public static bool Active { get; private set; }
        public static bool WantsIntro { get; private set; }

        sealed class StepResult
        {
            public int Index; public string Op; public bool Ok = true; public string Detail = ""; public long Ms;
            public void Fail(string why) { Ok = false; Detail = string.IsNullOrEmpty(Detail) ? why : Detail + " | " + why; }
        }

        sealed class LogError { public string Type, Message, Stack; public int Count; }

        string scriptPath, outDir;
        JObject script;
        GameRoot root;
        readonly List<StepResult> results = new List<StepResult>();
        readonly List<string> screenshots = new List<string>();
        readonly List<string> commandErrors = new List<string>();
        readonly List<string> notes = new List<string>();
        readonly List<LogError> logErrors = new List<LogError>();
        readonly Dictionary<string, LogError> logErrorByKey = new Dictionary<string, LogError>();
        readonly StringBuilder logText = new StringBuilder();
        readonly object logLock = new object();
        int warnings;
        int desiredSpeed = 5;
        long tickBase;
        float startTime, timeoutSec = 900f;
        bool finished;
        DateTime startedUtc;

        // ------------------------------------------------------------------ activation

        static string ArgValue(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string path = ArgValue(ArgScript);
            if (string.IsNullOrEmpty(path)) return;          // normal game: nothing happens
            var go = new GameObject("AutoTestRunner");
            DontDestroyOnLoad(go);
            var r = go.AddComponent<AutoTestRunner>();
            r.scriptPath = path;
            Active = true;
            try { string p = File.Exists(path) ? path : Path.GetFullPath(Path.Combine(Application.dataPath, "..", path)); WantsIntro = File.Exists(p) && ((bool?)JObject.Parse(File.ReadAllText(p))["intro"] ?? false); }
            catch (Exception) { WantsIntro = false; }
        }

        void Awake()
        {
            Application.runInBackground = true;                   // a window that loses focus must not freeze the test
            startedUtc = DateTime.UtcNow;
            startTime = Time.realtimeSinceStartup;
            outDir = ArgValue(ArgOut);
            if (string.IsNullOrEmpty(outDir))
            {
                string baseDir = Application.isEditor ? Path.GetFullPath(Path.Combine(Application.dataPath, "..")) : Directory.GetCurrentDirectory();
                outDir = Path.Combine(baseDir, "Tools", "autotest", "out", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            }
            outDir = Path.GetFullPath(outDir);
            Directory.CreateDirectory(outDir);
            Application.logMessageReceivedThreaded += OnLog;
        }

        void OnDestroy() { Application.logMessageReceivedThreaded -= OnLog; }

        void Start() { StartCoroutine(Main()); }

        void OnLog(string condition, string stack, LogType type)
        {
            lock (logLock)
            {
                logText.Append('[').Append(type).Append("] ").Append(condition).Append('\n');
                if (type == LogType.Warning) { warnings++; return; }
                if (type == LogType.Log) return;
                // Error / Exception / Assert: a failure. Repeats (e.g. an exception on every OnGUI) are folded into one entry.
                string firstStack = stack != null ? stack.Split('\n')[0] : "";
                string key = type + "|" + condition + "|" + firstStack;
                LogError e;
                if (!logErrorByKey.TryGetValue(key, out e))
                {
                    e = new LogError { Type = type.ToString(), Message = condition, Stack = stack };
                    logErrorByKey[key] = e; logErrors.Add(e);
                }
                e.Count++;
            }
        }

        void Note(string s) { notes.Add(s); lock (logLock) logText.Append("[autotest] ").Append(s).Append('\n'); }

        void Update()
        {
            if (finished || Time.realtimeSinceStartup - startTime <= timeoutSec) return;
            results.Add(new StepResult { Index = results.Count, Op = "timeout", Ok = false, Detail = "script exceeded " + timeoutSec + " s" });
            Finish();
        }

        // ------------------------------------------------------------------ main loop

        IEnumerator Main()
        {
            string fatal = null;
            try
            {
                string p = scriptPath;
                if (!Path.IsPathRooted(p) && !File.Exists(p) && Application.isEditor) p = Path.GetFullPath(Path.Combine(Application.dataPath, "..", p));
                if (!File.Exists(p)) fatal = "script not found: " + scriptPath;
                else { script = JObject.Parse(File.ReadAllText(p)); timeoutSec = (float?)script["timeout"] ?? 900f; }
            }
            catch (Exception e) { fatal = "cannot read script: " + e.Message; }
            if (fatal != null) { results.Add(new StepResult { Op = "load_script", Ok = false, Detail = fatal }); script = script ?? new JObject(); Finish(); yield break; }

            // wait for the game to load its data
            float t0 = Time.realtimeSinceStartup;
            while ((root = FindFirstObjectByType<GameRoot>()) == null && Time.realtimeSinceStartup - t0 < 15f) yield return null;
            if (root == null) { root = new GameObject("GameRoot").AddComponent<GameRoot>(); Note("no GameRoot in the scene - created one"); }
            while (root.Sim == null && string.IsNullOrEmpty(root.LoadError) && Time.realtimeSinceStartup - t0 < 180f) yield return null;
            if (root.Sim == null)
            {
                results.Add(new StepResult { Op = "load_game", Ok = false, Detail = string.IsNullOrEmpty(root.LoadError) ? "game did not load in 180 s" : root.LoadError });
                Finish(); yield break;
            }
            tickBase = root.Sim.State.Tick;
            // GS_LANG=ru (environment of the process, set before Tools/autotest/run.ps1): the whole script runs in that language (screenshots in Russian without a second script)
            string envLang = Environment.GetEnvironmentVariable("GS_LANG");
            if (!string.IsNullOrEmpty(envLang)) { root.SetLanguage(envLang.ToLowerInvariant()); Note("language from GS_LANG: " + envLang); }
            yield return null;

            bool stopOnFail = (bool?)script["stop_on_fail"] ?? false;
            var steps = script["steps"] as JArray ?? new JArray();
            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i] as JObject;
                var r = new StepResult { Index = i, Op = step != null ? (string)step["op"] : "?" };
                results.Add(r);
                long t = DateTime.UtcNow.Ticks;
                if (step == null) r.Fail("step is not an object");
                else yield return Safe(Dispatch(step, r), r);
                r.Ms = (DateTime.UtcNow.Ticks - t) / TimeSpan.TicksPerMillisecond;
                Note("step " + i + " " + r.Op + (r.Ok ? " ok" : " FAILED") + (r.Detail.Length > 0 ? ": " + r.Detail : ""));
                if (finished || !r.Ok && stopOnFail) break;
            }
            Finish();
        }

        /// <summary>Runs a step coroutine; a C# exception becomes a failed step instead of killing the run.</summary>
        IEnumerator Safe(IEnumerator inner, StepResult r)
        {
            while (true)
            {
                object cur;
                try { if (!inner.MoveNext()) yield break; cur = inner.Current; }
                catch (Exception e) { r.Fail("exception " + e.GetType().Name + ": " + e.Message); Note(e.ToString()); yield break; }
                yield return cur;
            }
        }

        IEnumerator Dispatch(JObject s, StepResult r)
        {
            switch ((string)s["op"])
            {
                case "start_game": return StartGame(s, r);
                case "wait_days": return WaitDays(s, r);
                case "set_speed": return Instant(() => { desiredSpeed = Mathf.Clamp((int)s["n"], 1, 5); r.Detail = "speed " + desiredSpeed; });
                case "click_tile": return ClickTile(s, r);
                case "box_select": return Instant(() => BoxSelect(s, r));
                case "select_units": return Instant(() => SelectUnits(s, r));
                case "command": return Instant(() => RunCommand(s, r));
                case "debug": return Instant(() => DebugOp(s, r));
                case "open_panel": return OpenPanel(s, r);
                case "hover": return HoverStep(s, r);
                case "ui": return Instant(() => UiAction(s, r));
                case "camera": return CameraStep(s, r);
                case "screenshot": return Screenshot(s, r);
                case "assert": return Instant(() => Assert(s, r));
                case "log": return Instant(() => { Note("log: " + (string)s["text"]); r.Detail = (string)s["text"]; });
                case "perf": return Perf(s, r);
                case "anim_clock": return Instant(() => AnimClockStep(s, r));
                case "globe": return Instant(() => GlobeStep(s, r));
                case "intro": return Instant(() => IntroStep(s, r));
            }
            r.Fail("unknown op '" + (string)s["op"] + "'");
            return Instant(() => { });
        }

        static IEnumerator Instant(Action a) { a(); yield break; }

        // ------------------------------------------------------------------ steps

        IEnumerator StartGame(JObject s, StepResult r)
        {
            int c = Country(s["country"]);
            if (!root.Sim.State.Countries[c].Alive) { r.Fail("country is dead"); yield break; }
            if (s["mode"] != null) root.Sim.State.GameMode = (string)s["mode"] == "cycles" ? GameModes.Cycles : GameModes.Sandbox;   // "mode": "cycles" = a Cycles game (the map menu's Cycles)
            root.StartAs(c);
            root.Select(-1);                                      // like a fresh game: no tile selected, no stale picker card
            root.Speed = 0;
            tickBase = root.Sim.State.Tick;
            r.Detail = "playing as " + root.Sim.State.Countries[c].Tag;
            yield return null;
        }

        IEnumerator WaitDays(JObject s, StepResult r)
        {
            if (root.Current != GameRoot.Phase.Playing) { r.Fail("not in the Playing phase (start_game first)"); yield break; }
            int n = (int)s["n"];
            float limit = (float?)s["timeout"] ?? Mathf.Max(60f, n * 1.0f);
            long target = root.Sim.State.Tick + n;
            float t0 = Time.realtimeSinceStartup;
            int frames = 0;
            while (root.Sim.State.Tick < target)
            {
                if (Time.realtimeSinceStartup - t0 > limit) { r.Fail("timeout after " + limit + " s at tick " + root.Sim.State.Tick + "/" + target); break; }
                root.Current = GameRoot.Phase.Playing;
                root.Speed = desiredSpeed;                       // war declarations auto-pause the game; keep going
                root.TickLimit = (int)(target - root.Sim.State.Tick);
                frames++;
                yield return null;
            }
            root.Speed = 0;
            root.TickLimit = int.MaxValue;
            r.Detail = "now " + root.Sim.State.Date + " (tick " + root.Sim.State.Tick + "), " + frames + " frames, " + (Time.realtimeSinceStartup - t0).ToString("0.0", CultureInfo.InvariantCulture) + " s";
            yield return null;
        }

        IEnumerator ClickTile(JObject s, StepResult r)
        {
            int tile = Tile(s["tile"]);
            root.ClickTile(tile, (bool?)s["shift"] ?? false);
            if ((bool?)s["focus"] ?? true) root.Cam.FocusOn(MapSpace.Center(root.Sim.Graph, tile));
            r.Detail = "tile " + tile + ", selected units " + root.Units.Selected.Count;
            yield return null;
        }

        IEnumerator OpenPanel(JObject s, StepResult r)
        {
            string name = ((string)s["name"] ?? "").ToLowerInvariant();
            if (name.StartsWith("map_"))
            {
                MapMode m;
                if (!Enum.TryParse(name.Substring(4), true, out m)) { r.Fail("unknown map mode " + name); yield break; }
                root.SetMapMode(m);
            }
            else if (name == "pick_country")
            {
                // the lore card: only shown in the PickCountry phase with a tile of the country selected
                root.Current = GameRoot.Phase.PickCountry;
                root.Speed = 0;
                int c = s["country"] != null ? Country(s["country"]) : 0;
                int cap = root.Sim.State.Countries[c].CapitalRegion;
                int tile = cap >= 0 ? root.Sim.State.Regions[cap].CityTile : -1;
                root.Select(tile);
                if (tile >= 0) root.Cam.FocusOn(MapSpace.Center(root.Sim.Graph, tile));
            }
            else if (!root.Hud.OpenPanel(name, (string)s["tab"])) { r.Fail("unknown panel '" + name + "'" + (s["tab"] != null ? " / tab '" + (string)s["tab"] + "'" : "")); yield break; }
            r.Detail = name;
            yield return null;
        }

        IEnumerator HoverStep(JObject s, StepResult r)
        {
            if (s["tile"] != null || s["selected"] != null) { float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 0.9f) yield return null; }   // let the camera glide finish before converting a tile to screen coordinates
            Hover(s, r);
        }

        void Hover(JObject s, StepResult r)
        {
            if ((bool?)s["selected"] == true)   // hover over the first selected division
            {
                int best = -1; foreach (int id in root.Units.Selected) { UnitState su; if (root.Sim.Cache.UnitById.TryGetValue(id, out su) && (best < 0 || su.Id < best)) best = su.Id; }
                if (best < 0) { r.Fail("nothing selected to hover"); return; }
                s["tile"] = root.Sim.Cache.UnitById[best].Tile;
            }
            if (s["tile"] != null)   // hover over a map tile: convert its centre to the HUD canvas (900 units high)
            {
                Vector3 p = root.Cam.Cam.WorldToScreenPoint(MapSpace.Center(root.Sim.Graph, Tile(s["tile"])));
                float k = 900f / Screen.height;
                root.Hud.SetHover(new Vector2(p.x * k, (Screen.height - p.y) * k));
                r.Detail = "hover tile " + Tile(s["tile"]);
                return;
            }
            if (s["x"] == null || s["y"] == null) { root.Hud.SetHover(null); r.Detail = "released"; return; }
            root.Hud.SetHover(new Vector2((float)s["x"], (float)s["y"]));
            r.Detail = "hover " + (float)s["x"] + "," + (float)s["y"];
        }

        /// <summary>
        /// perf{frames=300, label?}: average and 95th-percentile frame time with vSync and the frame cap off (restored afterwards);
        /// the game stays paused, so it measures drawing only. Recorded in the step detail and in report.json "perf".
        /// </summary>
        /// "player": true keeps vSync and the frame cap as the player has them (frame pacing as seen on the monitor) and adds p99, max,
        /// the hitches (frames over 1.5x the median) and the monitor's refresh rate.
        IEnumerator Perf(JObject s, StepResult r)
        {
            int n = (int?)s["frames"] ?? 300;
            bool player = (bool?)s["player"] ?? false;
            int vs = QualitySettings.vSyncCount, fr = Application.targetFrameRate;
            if (!player) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; }
            for (int i = 0; i < 30; i++) yield return null;      // warm up
            var ms = new List<float>(n); var hitchAt = new StringBuilder(); float t0 = Time.unscaledTime;
            var gc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame"); long gcSum = 0;
            float hitchMs = 2000f / Mathf.Max(30f, (float)Screen.currentResolution.refreshRateRatio.value);   // two monitor frames
            for (int i = 0; i < n; i++)
            {
                yield return null; float d = Time.unscaledDeltaTime * 1000f; ms.Add(d);
                if (gc.Valid) gcSum += gc.LastValue;
                if (player && d > hitchMs && hitchAt.Length < 200) hitchAt.Append(hitchAt.Length > 0 ? " " : "").Append((Time.unscaledTime - t0).ToString("0.00", CultureInfo.InvariantCulture)).Append("s:").Append(d.ToString("0", CultureInfo.InvariantCulture)).Append("ms");
            }
            gc.Dispose();
            QualitySettings.vSyncCount = vs; Application.targetFrameRate = fr;
            ms.Sort(); float sum = 0f; foreach (float m in ms) sum += m;
            var inv = CultureInfo.InvariantCulture;
            string line = ((string)s["label"] ?? "perf") + " " + Screen.width + "x" + Screen.height + ": avg " + (sum / n).ToString("0.00", inv) + " ms, p95 " + ms[(int)(n * 0.95f)].ToString("0.00", inv) + " ms over " + n + " frames";
            if (player)
            {
                float med = ms[n / 2]; int hitches = 0; foreach (float m in ms) if (m > med * 1.5f) hitches++;
                line += ", p99 " + ms[Mathf.Min(n - 1, (int)(n * 0.99f))].ToString("0.00", inv) + " ms, max " + ms[n - 1].ToString("0.00", inv) + " ms, median " + med.ToString("0.00", inv)
                    + " ms, hitches (>1.5x median) " + hitches + ", vSync " + vs + ", cap " + fr + ", monitor " + Screen.currentResolution.refreshRateRatio.value.ToString("0.#", inv) + " Hz"
                    + ", GC alloc " + (gcSum / 1024f / n).ToString("0.0", inv) + " KB/frame" + (hitchAt.Length > 0 ? ", hitches at " + hitchAt : "");
            }
            perfLines.Add(line); Note(line);
            r.Detail = line;
        }

        readonly List<string> perfLines = new List<string>();

        /// <summary>
        /// globe{show, lon?, unroll?, tilt?, radius?, backdrop?, hud?}: the GlobeView on its own (item 4 checks): lon = rotation in degrees (0 = the map centre faces you),
        /// unroll 0..1, tilt in degrees (pole check only), radius = share of the screen height, backdrop = the black sheet, hud=false hides the HUD.
        /// </summary>
        /// <summary>intro{action: restart | key | click | click_outside | transition_at{p} | finish | check}: drives the intro like the player would (freeze the clock with anim_clock for exact frames).
        /// transition_at: the crumple transition at p (0 = the click, 0.5 = the ball opening, 1 = the flat sheet on the map; the cross-fade when Map animations are off).
        /// hint_min / hint_max: the hint's opacity must lie in that range (check = no action, only the checks).</summary>
        void IntroStep(JObject s, StepResult r)
        {
            var it = root.Intro; string a = ((string)s["action"] ?? "").ToLowerInvariant();
            switch (a)
            {
                case "restart": root.Current = GameRoot.Phase.Intro; it.Begin(); break;
                case "key": it.Input(false, true, Vector2.zero); break;
                case "click": it.ClickGlobe(); break;                                                     // a click on the globe
                case "click_outside": it.Input(true, false, new Vector2(4f, 4f)); break;                    // a click on the black corner
                case "transition_at": it.JumpToTransition((float?)s["p"] ?? 0.5f); break;
                case "finish": it.Finish(); break;
                case "check": break;
                default: r.Fail("unknown intro action '" + a + "'"); return;
            }
            r.Detail = a + " -> stage " + it.Current + ", transition " + it.TransitionNow.ToString("0.00", CultureInfo.InvariantCulture) + ", open " + it.UnrollNow.ToString("0.00", CultureInfo.InvariantCulture) + ", crumple " + it.CrumpleNow.ToString("0.00", CultureInfo.InvariantCulture) + ", hint " + it.HintAlpha.ToString("0.00", CultureInfo.InvariantCulture) + ", phase " + root.Current;
            if (s["hint_min"] != null && it.HintAlpha < (float)s["hint_min"] - 0.005f) r.Fail("hint opacity " + it.HintAlpha.ToString("0.00", CultureInfo.InvariantCulture) + " < " + (float)s["hint_min"]);
            if (s["hint_max"] != null && it.HintAlpha > (float)s["hint_max"] + 0.005f) r.Fail("hint opacity " + it.HintAlpha.ToString("0.00", CultureInfo.InvariantCulture) + " > " + (float)s["hint_max"]);
            if (s["expect"] != null && !string.Equals((string)s["expect"], it.Current.ToString(), StringComparison.OrdinalIgnoreCase)) r.Fail("expected stage " + (string)s["expect"] + ", got " + it.Current);
        }

        void GlobeStep(JObject s, StepResult r)
        {
            var g = root.Globe;
            bool show = (bool?)s["show"] ?? true;
            if (show && !g.Built) g.Build(root.Map);
            var cam = root.Cam.Cam;
            g.Center = new Vector2(cam.transform.position.x, cam.transform.position.y);
            g.Radius = ((float?)s["radius"] ?? 0.42f) * 2f * cam.orthographicSize;
            g.Lon0 = ((float?)s["lon"] ?? 0f) * Mathf.Deg2Rad;
            g.Unroll = (float?)s["unroll"] ?? 0f;
            g.TiltForTest = ((float?)s["tilt"] ?? 0f) * Mathf.Deg2Rad;
            g.BackdropAlpha = ((bool?)s["backdrop"] ?? true) ? 1f : 0f;
            g.SetVisible(show);
            g.Apply();
            root.Hud.Suppressed = show && !((bool?)s["hud"] ?? false);
            r.Detail = show ? "globe lon " + (float?)s["lon"] + " unroll " + g.Unroll + " tilt " + (float?)s["tilt"] : "globe hidden";
        }

        /// <summary>anim_clock{freeze:true} holds the view animation clock, {advance:s} moves it on, {release:true} lets it run (AnimClock).</summary>
        void AnimClockStep(JObject s, StepResult r)
        {
            if (s["animations"] != null) AnimClock.MapAnimations = (bool)s["animations"];   // first: a release step may switch them back on (PlayerPrefs: a test must leave them as it found them)
            if ((bool?)s["release"] == true) { AnimClock.Release(); r.Detail = "released, map animations " + (AnimClock.MapAnimations ? "on" : "off"); return; }
            if ((bool?)s["freeze"] == true) AnimClock.Freeze();
            if (s["advance"] != null) AnimClock.Advance((float)s["advance"]);
            r.Detail = "clock " + AnimClock.Now.ToString("0.000", CultureInfo.InvariantCulture) + (AnimClock.Frozen ? " (frozen)" : "") + ", map animations " + (AnimClock.MapAnimations ? "on" : "off");
        }

        IEnumerator CameraStep(JObject s, StepResult r)
        {
            if ((bool?)s["whole"] == true) root.Cam.Frame(MapSpace.Bounds(root.Sim.Graph));   // the whole-world view of a new game
            if (s["tile"] != null) root.Cam.FocusOn(MapSpace.Center(root.Sim.Graph, Tile(s["tile"])));
            if (s["size"] != null) root.Cam.SetSize((float)s["size"]);
            yield return null;
        }

        IEnumerator Screenshot(JObject s, StepResult r)
        {
            string name = Sanitize((string)s["name"] ?? "shot");
            if (Application.isEditor && Application.isBatchMode) { r.Fail("the batch-mode editor does not render, so there is nothing to capture; run.ps1 -Mode Player"); yield break; }
            int saved = root.Speed;
            bool keep = (bool?)s["keep_speed"] == true;           // keep_speed: the clock keeps running while the picture is taken (the top-bar clock and its tooltip)
            if (!keep) root.Speed = 0;                            // the picture shows exactly the state the step list reached
            float t0 = Time.realtimeSinceStartup;
            int frames = 0;
            while (frames < 4 || Time.realtimeSinceStartup - t0 < 0.5f) { frames++; yield return null; }   // let IMGUI relayout and the camera glide settle
            yield return new WaitForEndOfFrame();                 // after IMGUI has rendered
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            string file = Path.Combine(outDir, screenshots.Count.ToString("00") + "_" + name + ".png");
            File.WriteAllBytes(file, tex.EncodeToPNG());
            r.Detail = Path.GetFileName(file) + " " + tex.width + "x" + tex.height;
            UnityEngine.Object.Destroy(tex);
            screenshots.Add(Path.GetFileName(file));
            root.Speed = saved;
        }

        static string Sanitize(string n)
        {
            var sb = new StringBuilder();
            foreach (char c in n) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.Length > 0 ? sb.ToString() : "shot";
        }

        /// <summary>HUD actions by name: the same methods the buttons call (form_army, select_army, assign_general, general_list, create_front, army_mode, train, reinforce, supply_overlay, form_army_popup).</summary>
        void UiAction(JObject s, StepResult r)
        {
            string action = ((string)s["action"] ?? "").ToLowerInvariant();
            var hud = root.Hud; var me = root.Player;
            bool ok = true;
            switch (action)
            {
                case "form_army": ok = hud.FormArmy((string)s["name"]); break;
                case "save_game": root.SaveGame(); break;                        // F5
                case "load_game": root.LoadGame(); break;                        // F9 (a loaded game never shows the start hint)
                case "start_hint_build": ok = hud.StartHintBuild(); break;      // the chip's "Build supply point" button
                case "start_hint_dismiss": root.DismissStartHint(); break;      // the chip's close button
                case "form_army_popup": hud.BeginNaming(); break;
                case "toast": hud.Toast((string)s["text"] ?? "Toast", s["seconds"] != null ? (float)s["seconds"] : 3f, (string)s["icon"]); break;   // the toast component, for the style sample
                case "language": root.SetLanguage(((string)s["lang"] ?? "en").ToLowerInvariant()); break;                         // en | ru (styles rebuild: Cyrillic uses another face)
                case "select_army":
                    {
                        string name = (string)s["name"]; int id = 0;
                        foreach (var g in me.Groups) if (name == null || g.Name == name) id = g.Id;
                        if (id == 0) { r.Fail("no army group '" + name + "'"); return; }
                        hud.SelectArmy(id); break;
                    }
                case "assign_general":
                    {
                        int id = 0;
                        if (s["commander"] != null && s["commander"].Type == JTokenType.Integer) id = (int)s["commander"];
                        else
                        {
                            int pick = s["index"] != null ? (int)s["index"] : 0, i = 0;   // "index": n-th free commander in list order
                            foreach (var m in me.Commanders) if (m.AssignedArmy == 0) { if (i++ == pick) { id = m.Id; break; } }
                        }
                        if (id == 0) { r.Fail("no free commander"); return; }
                        ok = hud.AssignGeneral(id); r.Detail = "commander " + id; break;
                    }
                case "army_select_ui":     // click on an army counter / card: select it and open its window; "focus":true = a double click (the camera goes there)
                case "army_card_click":
                    {
                        string name = (string)s["name"]; int id = 0;
                        foreach (var g in me.Groups) if (name == null || g.Name == name || (g.Reserve && name == "Reserve")) id = g.Id;
                        if (id == 0) { r.Fail("no army group '" + name + "'"); return; }
                        if (action == "army_card_click") hud.ArmyCardClick(id); else ok = hud.SelectArmyUi(id, s["focus"] != null && (bool)s["focus"]);
                        break;
                    }
                case "army_window": if (s["open"] == null || (bool)s["open"]) { if (!hud.ArmyWindowOpen) hud.ToggleArmyWindow(); } else hud.CloseArmyWindow(); break;
                case "army_section": hud.ArmySectionToggle((string)s["key"]); break;      // front | train | plans | general | divs: open / close that section of the army window
                case "close_panel": hud.ClosePanel(); break;                              // Esc
                case "menu_open": hud.EnterMapMenu(); ok = hud.MenuOpen((string)s["item"]); break;            // a click on a menu region of the map menu (the panel unfolds)
                case "menu_close": ok = hud.MenuClose(); break;                                                 // Esc / a click outside: the panel folds back
                case "menu_hover":                                                                               // the mouse on a menu region (its label point)
                    {
                        hud.EnterMapMenu(); var p = hud.MenuLabelCanvas((string)s["item"]);
                        if (p == null) { r.Fail("no menu item '" + (string)s["item"] + "'"); return; }
                        hud.SetHover(p.Value); r.Detail = "canvas " + p.Value.x.ToString("0") + "," + p.Value.y.ToString("0") + " -> " + (hud.MenuActionAtCanvas(p.Value) ?? "none"); break;
                    }
                case "speed": root.Speed = Mathf.Clamp((int?)s["n"] ?? 1, 0, 5); root.TickLimit = (int?)s["max_days"] ?? int.MaxValue; break;   // the speed buttons: the clock runs until the next step pauses it (max_days caps the days it may run)
                case "general_list": hud.SetGeneralList(s["open"] == null || (bool)s["open"]); break;
                case "front_pick": ok = hud.StartFrontPick(); break;                                   // Create front / hotkey F: enters (or leaves) the border picking mode
                case "pick_hover": hud.HoverBorder(s["tile"] == null ? -1 : Tile(s["tile"])); break;   // the mouse stands on this tile: its stretch lights up
                case "pick_click": ok = hud.ClickBorder(Tile(s["tile"]), s["end_tile"] != null ? Tile(s["end_tile"]) : -1, s["shift"] == null || (bool)s["shift"]); break;   // click (or drag tile -> end_tile) on a stretch; a drag is Shift + drag unless "shift":false (then it is a plain drag = the whole stretch)
                case "pick_cancel": hud.CancelBorderPick(); break;
                case "pick_build_supply": ok = hud.PickBuildSupply(); break;                           // the banner button: supply point for the border pointed at last
                case "army_build_supply": ok = hud.BuildSupplyForArmy(); break;                        // the army panel button: supply point for the front of the selected army
                case "flash_borders": hud.FlashBorders(s["seconds"] != null ? (float)s["seconds"] : 2f); break;
                case "standing_front": ok = hud.CreateStandingFront(Country(s["country"])); break;
                case "auto_cover": { bool want = s["on"] == null || (bool)s["on"]; ok = me.AutoCover == want || hud.ToggleAutoCover(); break; }
                case "direction_mode": ok = hud.SetDirectionMode((int)(long)s["index"], ((string)s["mode"] ?? "hold").ToLowerInvariant() == "attack"); break;
                case "army_mode": ok = hud.SetArmyMode(((string)s["mode"] ?? "hold").ToLowerInvariant() == "attack"); break;
                case "selection_panel": hud.SetSelectionPanel(s["open"] == null || (bool)s["open"]); break;   // the right region panel: slim header or open
                case "log_pin": hud.SetLogPinned(s["on"] == null || (bool)s["on"]); break;                       // the event log: last 3 lines or the history
                case "disband_ask": ok = hud.AskDisband(); break;                                               // Disband button: the confirm panel
                case "disband_confirm": ok = hud.ConfirmDisband(); break;
                case "train": ok = hud.TrainArmy(); break;
                case "reinforce": ok = hud.ToggleReinforce(); break;
                case "supply_overlay": root.SetMapMode((s["on"] == null || (bool)s["on"]) ? MapMode.Supply : MapMode.Political); break;
                case "deal_open": ok = hud.OpenDeal(s["war"] != null ? (int)s["war"] : 0); break;
                case "deal_pick": ok = hud.DealToggle(RegionIndex(s["region"]), (bool?)s["on"] ?? true); break;
                case "deal_accept": ok = hud.DealAccept(); break;
                case "deal_white": ok = hud.DealWhitePeace(); break;
                case "deal_close": hud.CloseDeal(); break;
                // the end of a cycle (GameHud.Cycle.cs): what the buttons of the cycle pages do
                case "cycle_continue": ok = hud.CycleContinue(); break;                                                  // "Choose your Legacy" on the summary page
                case "cycle_pick": ok = hud.CyclePick(OfferCard(s)); break;                                             // "Take" on a card: {"index": 0..2} or {"card": "legacy_..."}
                case "cycle_replace": { var me2 = root.Player; int k = (int?)s["index"] ?? 0; ok = me2 != null && k < me2.Legacy.Count && hud.CycleReplace(s["card"] != null ? (string)s["card"] : me2.Legacy[k].Id); break; }   // "Give up" on a held card
                case "cycle_back": hud.CycleBack(); break;
                case "legacy_fill":   // test scaffolding: the player already holds cards (fills the legacy so the replacement dialog can be shown); no "cards" = the first cards not offered
                {
                    var me3 = root.Player; me3.Legacy.Clear();
                    var offered = Legacy.OfferOf(root.Sim.State, me3.Index);
                    if (s["cards"] != null) foreach (var id in (JArray)s["cards"]) me3.Legacy.Add(new LegacyCard { Id = (string)id, Target = -1, Cycle = 0 });
                    else foreach (var id in Legacy.Cards) if (me3.Legacy.Count < root.Sim.Db.Rules.LegacyMaxCards && (offered == null || !offered.Cards.Contains(id)) && id != Legacy.Revanche && id != Legacy.OldOaths) me3.Legacy.Add(new LegacyCard { Id = id, Target = -1, Cycle = 0 });
                    break;
                }
                default: r.Fail("unknown ui action '" + action + "'"); return;
            }
            if (!ok && !((bool?)s["expect_fail"] ?? false)) r.Fail("ui action " + action + " failed" + (root.LastCommandError != null ? " (" + root.LastCommandError + ")" : ""));
            r.Detail = (string.IsNullOrEmpty(r.Detail) ? "" : r.Detail + ", ") + action + (ok ? " ok" : " refused");
        }

        void BoxSelect(JObject s, StepResult r)
        {
            var a = MapSpace.Center(root.Sim.Graph, Tile(s["from"]));
            var b = MapSpace.Center(root.Sim.Graph, Tile(s["to"]));
            var rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x) - 0.5f, Mathf.Min(a.y, b.y) - 0.5f, Mathf.Max(a.x, b.x) + 0.5f, Mathf.Max(a.y, b.y) + 0.5f);
            root.BoxSelect(rect, (bool?)s["shift"] ?? false);   // the same method the mouse drag calls
            r.Detail = root.Units.Selected.Count + " units";
            if (root.Units.Selected.Count == 0) r.Fail("box selected no units of the player");
        }

        void SelectUnits(JObject s, StepResult r)
        {
            var sel = root.Units.Selected;
            var st = root.Sim.State;
            int me = st.PlayerCountry;
            if (!((bool?)s["add"] ?? false)) sel.Clear();
            if ((bool?)s["clear"] ?? false) { root.Units.Sync(); r.Detail = "cleared"; return; }
            int tile = s["tile"] != null ? Tile(s["tile"]) : -1;
            int region = s["region"] != null ? RegionIndex(s["region"]) : -1;
            var ids = s["ids"] as JArray;
            foreach (var u in st.Units)
            {
                if (u.Owner != me) continue;
                bool hit = (bool?)s["all"] ?? false;
                if (tile >= 0 && u.Tile == tile) hit = true;
                if (region >= 0 && st.Tiles[u.Tile].Region == region) hit = true;
                if (ids != null) foreach (var id in ids) if ((int)id == u.Id) hit = true;
                if (hit) sel.Add(u.Id);
            }
            root.Units.Sync();
            r.Detail = sel.Count + " units";
            if (sel.Count == 0) r.Fail("no player units matched");
        }

        int debugTile = -1;

        /// <summary>Test scaffolding for situations that are slow to reach by playing (a cut-off division deep in enemy land).</summary>
        void DebugOp(JObject s, StepResult r)
        {
            var sim = root.Sim; var st = sim.State;
            string what = (string)s["what"];
            if (what == "transfer_regions")   // {country, from, count}: the first `count` regions of `from` that border `country` pass to it (as in a peace deal), so the ghost borders show after a reset
            {
                int to = Country(s["country"]), from = Country(s["from"]), want = (int?)s["count"] ?? 1, done = 0;
                for (int ri = 0; ri < st.Regions.Count && done < want; ri++)
                {
                    if (st.Regions[ri].Owner != from) continue;
                    bool border = false;
                    foreach (var l in st.Links) if ((l.A == ri && st.Regions[l.B].Owner == to) || (l.B == ri && st.Regions[l.A].Owner == to)) { border = true; break; }
                    int left = 0; foreach (var rg in st.Regions) if (rg.Owner == from) left++;
                    if (!border || left <= 1) continue;
                    DiplomacySystem.TransferRegion(sim, ri, to); done++;
                }
                root.RefreshMapNow(false);
                r.Detail = done + " regions of " + st.Countries[from].Tag + " now belong to " + st.Countries[to].Tag;
                return;
            }
            if (what == "scar_counters")   // {country, count}: battle and front counters on `count` border tiles of the country (alternately), so the Great Coming leaves scars there
            {
                int sc = Country(s["country"]), want = (int?)s["count"] ?? 6, done = 0; var run = st.Cycle;
                for (int t = 0; t < st.Tiles.Length && done < want; t++)
                {
                    if (st.Tiles[t].Owner != sc) continue;
                    bool border = false;
                    for (int d = 0; d < TileGraph.MaxDegree && !border; d++) { int nb = sim.Graph.Neighbor(t, d); if (nb >= 0 && st.Tiles[nb].Owner >= 0 && st.Tiles[nb].Owner != sc) border = true; }
                    if (!border) continue;
                    if (done % 2 == 0) run.TileKills[t] += sim.Db.Rules.ScarBattleKills + 2; else run.TileFront[t] += sim.Db.Rules.ScarFrontierDays + 20;
                    done++; t += 40;   // spread over the border, not one cluster
                }
                r.Detail = done + " border tiles of " + st.Countries[sc].Tag + " got scar counters";
                return;
            }
            if (what == "occupy_region")
            {
                int oc = Country(s["country"]), ori = RegionIndex(s["region"]), moved = 0;
                foreach (int t in st.Regions[ori].Tiles) if (st.Tiles[t].Controller != oc) { sim.SetController(t, oc); moved++; }
                if (st.Regions[ori].CityTile >= 0 && (bool?)s["focus"] != false) root.Cam.FocusOn(MapSpace.Center(sim.Graph, st.Regions[ori].CityTile));
                if ((bool?)s["refresh"] == true) root.RefreshMapNow(true);   // redraw now, like a controller change in a tick (the border ink stroke runs)
                r.Detail = st.Countries[oc].Tag + " now holds " + moved + " tiles of " + st.Regions[ori].Id;
                return;
            }
            if (what == "capture_hub")   // a supply hub of a region changes hands (the captor holds its tile): the marker and the log line of a captured hub
            {
                int cc = Country(s["country"]), cri = RegionIndex(s["region"]), done = 0;
                foreach (var sp in new List<SupplyPointState>(st.SupplyPoints))
                    if (st.Tiles[sp.Tile].Region == cri && st.Tiles[sp.Tile].Controller != cc) { sim.SetController(sp.Tile, cc); done++; root.Cam.FocusOn(MapSpace.Center(sim.Graph, sp.Tile)); }
                root.RefreshMapNow();
                r.Detail = st.Countries[cc].Tag + " now holds " + done + " hub tile(s) of " + st.Regions[cri].Id;
                if (done == 0) r.Fail("no supply hub in that region (or already held)");
                return;
            }
            if (what == "find_unsupplied")   // log up to 4 own tiles a selected division can walk to over own land that have no supply on them or next to them (to write order scripts)
            {
                int me = root.Player.Index; UnitState from = null;
                foreach (int id in root.Units.Selected) { UnitState fu; if (sim.Cache.UnitById.TryGetValue(id, out fu)) { from = fu; break; } }
                var found = new List<int>();
                for (int t = 0; t < st.Tiles.Length && found.Count < 4 && from != null; t++)
                {
                    if (st.Tiles[t].Controller != me || st.Tiles[t].Owner != me || sim.Db.Terrains[st.Tiles[t].Terrain].IsWater || sim.Graph.Distance(from.Tile, t) < 2) continue;
                    bool near = sim.Cache.IsSupplied(me, t);
                    for (int d = 0; d < TileGraph.MaxDegree && !near; d++) { int nb = sim.Graph.Neighbor(t, d); if (nb >= 0 && sim.Cache.IsSupplied(me, nb)) near = true; }
                    if (near) continue;
                    var ids = new List<int>(root.Units.Selected);
                    if (new MoveUnitsCommand { CountryIndex = me, UnitIds = ids, TargetTile = t }.Validate(sim) != null) continue;   // the order itself must be accepted
                    var path = sim.Paths.FindPath(me, from.Tile, t);
                    if (path == null || path.Count == 0) continue;
                    bool own = true; foreach (int x in path) if (st.Tiles[x].Controller != me) own = false;
                    if (own) found.Add(t);
                }
                r.Detail = "unsupplied own tiles reachable from tile " + (from != null ? from.Tile : -1) + ": " + string.Join(",", found);
                Note("find_unsupplied: " + r.Detail);
                return;
            }
            if (what == "add_divisions")   // n new divisions of the first template appear in a named army, on the tile of its first division (to test the command limit)
            {
                string an = (string)s["army"]; int n = (int?)s["n"] ?? 1; ArmyGroup ag = null;
                foreach (var gg in root.Player.Groups) if (gg.Name == an) ag = gg;
                if (ag == null) { r.Fail("no army '" + an + "'"); return; }
                UnitState first = null; foreach (var uu in st.Units) if (uu.Owner == root.Player.Index && uu.Group == ag.Id) { first = uu; break; }
                if (first == null) { r.Fail("army has no division"); return; }
                for (int i = 0; i < n; i++) sim.SpawnUnit(root.Player.Index, root.Player.Templates[0].Id, first.Tile).Group = ag.Id;
                root.Units.Sync(); r.Detail = n + " divisions added to " + an; return;
            }
            if (what == "tension")   // world tension: {set: points} puts the value there (no log line), {add: points} changes it like a cause (threshold events + a "debug" cause)
            {
                if (s["set"] != null) st.Tension = Fx.FromDouble((double)s["set"]);
                if (s["add"] != null) TensionSystem.Add(sim, (string)s["key"] ?? "tension_cause_war", (int?)s["a"] ?? 0, (int?)s["b"] ?? 1, Fx.FromDouble((double)s["add"]));
                root.RefreshMapNow();   // the threshold events go to the log now
                r.Detail = "tension " + Fx.Format(st.Tension, 1) + ", " + st.TensionLog.Count + " causes";
                return;
            }
            if (what == "rearm_start_hint") { root.RearmStartHint(); r.Detail = "start hint re-armed"; return; }
            if (what == "remove_hubs")   // every supply hub of a country is gone (a country with almost no supply, for the start hint)
            {
                int rc = Country(s["country"]);
                foreach (var sp in new List<SupplyPointState>(st.SupplyPoints)) if (sp.Owner == rc) sim.RemoveSupplyPoint(sp, "removed");
                SupplySystem.ComputeMap(sim);   // the supply map is derived data: without a tick it would still show the hubs
                root.RefreshMapNow();
                r.Detail = "hubs of " + st.Countries[rc].Tag + " removed";
                return;
            }
            if (what == "war_score")
            {
                int wc = Country(s["country"]); double points = (double?)s["points"] ?? 0.0; bool found = false;
                foreach (var w in st.Wars)
                {
                    int side = WarScore.SideOf(w, wc);
                    if (side == 0) continue;
                    WarScore.Add(w, side == 1, Fx.FromDouble(points)); found = true;
                    r.Detail = "war #" + w.Id + " score " + Fx.Format(w.AttackerScore, 0) + " : " + Fx.Format(w.DefenderScore, 0);
                    break;
                }
                if (!found) r.Fail(st.Countries[wc].Tag + " is in no war");
                return;
            }
            if (what != "spawn_deep") { r.Fail("unknown debug '" + what + "'"); return; }
            int c = Country(s["country"]), enemy = Country(s["enemy"]), depth = (int?)s["depth"] ?? 3;
            var dist = new int[st.Tiles.Length]; var q = new List<int>();
            for (int t = 0; t < dist.Length; t++) { dist[t] = -1; if (sim.Cache.InNetwork(c, t)) { dist[t] = 0; q.Add(t); } }
            for (int i = 0; i < q.Count; i++)
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(q[i], d);
                    if (nb < 0 || dist[nb] >= 0 || st.Tiles[nb].Controller != enemy) continue;
                    var terrain = sim.Db.Terrains[st.Tiles[nb].Terrain];
                    if (!terrain.Passable || terrain.IsWater) continue;
                    dist[nb] = dist[q[i]] + 1; q.Add(nb);
                }
            int tile = -1;
            for (int t = 0; t < dist.Length && tile < 0; t++) if (dist[t] == depth && sim.Cache.UnitsAt(t).Count == 0) tile = t;
            if (tile < 0) { r.Fail("no free tile of " + st.Countries[enemy].Tag + " " + depth + " steps from the network of " + st.Countries[c].Tag); return; }
            var u = sim.SpawnUnit(c, st.Countries[c].Templates[0].Id, tile);
            u.Organization = Fx.Mul(Divisions.StatsOf(sim, u).MaxOrganization, Fx.FromDouble((double?)s["org"] ?? 0.0));
            debugTile = tile;
            root.Units.Selected.Clear(); root.Units.Selected.Add(u.Id); root.Units.Sync();
            root.Cam.FocusOn(MapSpace.Center(sim.Graph, tile));
            r.Detail = "division " + u.Id + " on tile " + tile + " (" + depth + " steps inside " + st.Countries[enemy].Tag + ")";
        }

        void RunCommand(JObject s, StepResult r)
        {
            string type = (string)s["type"];
            var t = FindCommandType(type);
            if (t == null) { r.Fail("unknown command '" + type + "'"); return; }
            var args = s["args"] as JObject ?? new JObject();
            var norm = new JObject();
            foreach (var kv in args) norm[kv.Key] = NormalizeArg(kv.Key, kv.Value);
            var cmd = (ICommand)norm.ToObject(t);
            var cb = cmd as CommandBase;
            if (cb != null && args["CountryIndex"] == null) cb.CountryIndex = root.Sim.State.PlayerCountry;
            root.Issue(cmd);
            string err = root.LastCommandError, expect = (string)s["expect"];
            r.Detail = t.Name + " -> " + (err ?? "ok");
            if (expect != null)
            {
                if ((expect == "ok" ? null : expect) != err) { r.Fail("expected " + expect + ", got " + (err ?? "ok")); commandErrors.Add(t.Name + ": expected " + expect + ", got " + (err ?? "ok")); }
            }
            else if (err != null) commandErrors.Add(t.Name + ": " + err);
        }

        static Type FindCommandType(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var t in typeof(ICommand).Assembly.GetTypes())
                if (typeof(ICommand).IsAssignableFrom(t) && !t.IsAbstract && (t.Name == name || t.Name == name + "Command")) return t;
            return null;
        }

        JToken NormalizeArg(string name, JToken v)
        {
            if (v.Type == JTokenType.String)
            {
                string str = (string)v;
                if (name == "UnitIds" && str == "selected") return new JArray(root.Units.Selected);
                if (name == "Target" || name == "CountryIndex" || name == "Country" || name == "Owner") return Country(v);
                if (name.Contains("Region")) return RegionIndex(v);
                if (name.Contains("Tile")) return Tile(v);
            }
            if (v.Type == JTokenType.Array && name.Contains("Tile"))
            {
                var arr = new JArray();
                foreach (var e in v) arr.Add(Tile(e));
                return arr;
            }
            return v;
        }

        void Assert(JObject s, StepResult r)
        {
            string what = (string)s["what"];
            var st = root.Sim.State;
            switch (what)
            {
                case "no_command_errors":
                    if (commandErrors.Count > 0) r.Fail(commandErrors.Count + " command error(s): " + string.Join("; ", commandErrors));
                    break;
                case "logo_clear":   // the logo and the menu plate lie over no menu island (Intro polish, item 3); also reports the variant and the reveal
                    {
                        string hit = root.Hud.MenuIslandUnder(root.Hud.LogoRect);
                        r.Detail = "logo " + root.Hud.LogoVariant + " at " + root.Hud.LogoRect + ", reveal " + root.Hud.LogoReveal.ToString("0.00", CultureInfo.InvariantCulture) + (hit != null ? ", over " + hit : ", clear");
                        if (hit != null) r.Fail("the logo covers the menu island of '" + hit + "'");
                        if (s["reveal_min"] != null && root.Hud.LogoReveal < (float)s["reveal_min"] - 0.005f) r.Fail("logo reveal " + root.Hud.LogoReveal + " < " + (float)s["reveal_min"]);
                        if (s["reveal_max"] != null && root.Hud.LogoReveal > (float)s["reveal_max"] + 0.005f) r.Fail("logo reveal " + root.Hud.LogoReveal + " > " + (float)s["reveal_max"]);
                        break;
                    }
                case "no_exceptions":
                    lock (logLock) if (logErrors.Count > 0) r.Fail(logErrors.Count + " logged error(s), first: " + logErrors[0].Message);
                    break;
                case "region_owner":
                    {
                        int ri = RegionIndex(s["region"]); int want = Country(s["owner"]);
                        r.Detail = st.Regions[ri].Id + " belongs to " + (st.Regions[ri].Owner >= 0 ? st.Countries[st.Regions[ri].Owner].Tag : "nobody");
                        if (st.Regions[ri].Owner != want) r.Fail(r.Detail + ", expected " + st.Countries[want].Tag);
                        break;
                    }
                case "war_count":
                    {
                        int min = (int?)s["min"] ?? 0, max = (int?)s["max"] ?? int.MaxValue;
                        r.Detail = st.Wars.Count + " wars";
                        if (st.Wars.Count < min || st.Wars.Count > max) r.Fail(r.Detail + ", expected " + min + ".." + (max == int.MaxValue ? "any" : max.ToString()));
                        break;
                    }
                case "country_alive":
                    {
                        int c = Country(s["id"]);
                        if (!st.Countries[c].Alive) r.Fail(st.Countries[c].Tag + " is not alive");
                        break;
                    }
                case "tile_owner":
                    {
                        int tile = Tile(s["tile"]);
                        int want = s["owner"] != null && s["owner"].Type == JTokenType.Integer && (int)s["owner"] < 0 ? -1 : Country(s["owner"]);
                        if (st.Tiles[tile].Owner != want) r.Fail("tile " + tile + " owner is " + st.Tiles[tile].Owner + ", expected " + want);
                        break;
                    }
                case "selected_units":
                    {
                        int n = root.Units.Selected.Count, min = (int?)s["min"] ?? 0, max = (int?)s["max"] ?? int.MaxValue;
                        r.Detail = n + " divisions selected";
                        if (n < min || n > max) r.Fail(r.Detail + ", expected " + min + ".." + (max == int.MaxValue ? "inf" : max.ToString()));
                        break;
                    }
                case "army_count":
                    {
                        int n = root.Player.Groups.Count, min = (int?)s["min"] ?? 0;
                        r.Detail = n + " army groups";
                        if (n < min) r.Fail(r.Detail + ", expected at least " + min);
                        break;
                    }
                case "direction_tiles":   // the player's front direction that contains `tile` has min..max tiles (a whole stretch against a part of it)
                    {
                        int tile = Tile(s["tile"]), found = -1;
                        foreach (var f in st.Fronts) if (f.Owner == root.Player.Index) foreach (var d in f.Directions) if (d.Tiles.Contains(tile)) found = d.Tiles.Count;
                        int min = (int?)s["min"] ?? 1, max = (int?)s["max"] ?? int.MaxValue;
                        r.Detail = "the direction of tile " + tile + " has " + found + " tiles";
                        if (found < min || found > max) r.Fail(r.Detail + ", expected " + min + ".." + (max == int.MaxValue ? "any" : max.ToString()));
                        break;
                    }
                case "army_on_front":
                    {
                        int n = 0; foreach (var u in st.Units) if (u.Owner == root.Player.Index && u.Direction != 0) n++;
                        int min = (int?)s["min"] ?? 1;
                        r.Detail = n + " divisions are on a front direction";
                        if (n < min) r.Fail(r.Detail + ", expected at least " + min);
                        break;
                    }
                case "order_warning":   // tiles marked by the "no supply there" order warning: min (default 1) / max
                    {
                        int n = root.Map.OrderWarnTiles.Count, min = (int?)s["min"] ?? (s["max"] != null ? 0 : 1), max = (int?)s["max"] ?? int.MaxValue;
                        r.Detail = n + " tiles marked: " + string.Join(",", root.Map.OrderWarnTiles);
                        if (n < min || n > max) r.Fail(r.Detail + ", expected " + min + ".." + (max == int.MaxValue ? "any" : max.ToString()));
                        break;
                    }
                case "toast_text":      // the toast that is on screen now contains `contains` (empty string = no toast must be showing)
                    {
                        string want = (string)s["contains"] ?? "", have = root.Hud.ToastText;
                        r.Detail = "toast: \"" + have + "\"";
                        if (want.Length == 0 ? have.Length != 0 : !have.Contains(want)) r.Fail(r.Detail + ", expected \"" + want + "\"");
                        break;
                    }
                case "supply_points":   // supply points of the player (also those under construction)
                    {
                        int n = 0; foreach (var sp in st.SupplyPoints) if (sp.Owner == root.Player.Index) n++;
                        int min = (int?)s["min"] ?? 1;
                        r.Detail = n + " supply points of the player";
                        if (n < min) r.Fail(r.Detail + ", expected at least " + min);
                        break;
                    }
                case "front_given":
                    {
                        bool any = false;
                        foreach (var f in st.Fronts) if (f.Owner == root.Player.Index && f.Directions.Count > 0) { if (f.Group != 0) any = true; foreach (var d in f.Directions) if (d.Group != 0) any = true; }
                        r.Detail = any ? "a front is given to an army" : "no front is given to an army";
                        if (!any) r.Fail(r.Detail);
                        break;
                    }
                case "units_count":
                    {
                        int c = Country(s["country"]), n = 0;
                        foreach (var u in st.Units) if (u.Owner == c) n++;
                        int min = (int?)s["min"] ?? 0, max = (int?)s["max"] ?? int.MaxValue;
                        r.Detail = st.Countries[c].Tag + " has " + n + " units";
                        if (n < min || n > max) r.Fail(r.Detail + ", expected " + min + ".." + (max == int.MaxValue ? "inf" : max.ToString()));
                        break;
                    }
                case "selected_home":   // every selected division is on land of its own side and not retreating any more
                    {
                        int n = 0, bad = 0;
                        foreach (int id in root.Units.Selected)
                        {
                            UnitState u; if (!root.Sim.Cache.UnitById.TryGetValue(id, out u)) { bad++; continue; }
                            n++; if (u.Retreating || !Retreat.IsHome(root.Sim, u)) bad++;
                            var ct = root.Sim.State.Tiles[u.Tile].Controller;
                            r.Detail += "div " + id + " tile " + u.Tile + " held by " + (ct >= 0 ? root.Sim.State.Countries[ct].Tag : "-") + ", network " + root.Sim.Cache.InNetwork(u.Owner, u.Tile) + ", supplied " + root.Sim.Cache.IsSupplied(u.Owner, u.Tile) + ", retreating " + u.Retreating + ", org " + Fx.Format(u.Organization, 0) + "; ";
                        }
                        r.Detail += n + " selected, " + bad + " not home";
                        if (n == 0 || bad > 0) r.Fail(r.Detail);
                        break;
                    }
                case "debug_tile_held_by":   // the tile of the last debug spawn still belongs to the country (nothing was captured on the way out)
                    {
                        int c = Country(s["country"]);
                        r.Detail = "tile " + debugTile + " is held by " + (st.Tiles[debugTile].Controller >= 0 ? st.Countries[st.Tiles[debugTile].Controller].Tag : "nobody");
                        if (debugTile < 0 || st.Tiles[debugTile].Controller != c) r.Fail(r.Detail + ", expected " + st.Countries[c].Tag);
                        break;
                    }
                case "army_window":   // the army window is open / closed: {"open": true|false}
                    {
                        bool want = (bool?)s["open"] ?? true; r.Detail = "army window " + (root.Hud.ArmyWindowOpen ? "open" : "closed");
                        if (root.Hud.ArmyWindowOpen != want) r.Fail(r.Detail + ", expected " + (want ? "open" : "closed"));
                        break;
                    }
                case "army_divisions":   // an army has `count` divisions: {"name": "Alpha" | "Reserve", "count": n}
                    {
                        string an = (string)s["name"]; int n = 0, want = (int)s["count"];
                        foreach (var gg in root.Player.Groups) if (gg.Name == an) foreach (var uu in st.Units) if (uu.Owner == root.Player.Index && uu.Group == gg.Id) n++;
                        r.Detail = an + " has " + n + " divisions";
                        if (n != want) r.Fail(r.Detail + ", expected " + want);
                        break;
                    }
                case "start_hint":   // the persistent supply hint chip: {"on": true|false}
                    {
                        bool want = (bool?)s["on"] ?? true;
                        r.Detail = "hint " + (root.StartHintActive ? "on (" + root.StartHintSupplied + " of " + root.StartHintBorder + " border tiles supplied)" : "off");
                        if (root.StartHintActive != want) r.Fail("start hint is " + (root.StartHintActive ? "on" : "off") + ", expected " + (want ? "on" : "off"));
                        break;
                    }
                case "days_elapsed":
                    {
                        long d = st.Tick - tickBase;
                        r.Detail = d + " days since start";
                        if (d < (int)s["min"]) r.Fail("only " + d + " days elapsed, expected at least " + (int)s["min"]);
                        break;
                    }
                case "cycle_stage":   // {"stage": "None|Erasing|Summary|Cards|Replace|PageTurn"}
                    {
                        string want = (string)s["stage"]; r.Detail = "stage " + root.Hud.Stage + ", phase " + root.Current;
                        if (!string.Equals(root.Hud.Stage.ToString(), want, StringComparison.OrdinalIgnoreCase)) r.Fail("cycle stage is " + root.Hud.Stage + ", expected " + want);
                        break;
                    }
                case "cycle_number":   // {"n": 2}: the running cycle; also checks the history has n - 1 records
                    {
                        int n = (int)s["n"]; r.Detail = "cycle " + st.CycleNumber + ", history " + st.CycleHistory.Count + ", scars " + st.Scars.Count + ", ghost owners " + st.GhostOwners.Count;
                        if (st.CycleNumber != n || st.CycleHistory.Count != n - 1) r.Fail("cycle " + st.CycleNumber + " with " + st.CycleHistory.Count + " records, expected " + n);
                        break;
                    }
                case "legacy_count":   // {"min": 1, "max": 3}: cards the player holds
                    {
                        int have = root.Player != null ? root.Player.Legacy.Count : -1; r.Detail = "legacy " + have;
                        if (have < ((int?)s["min"] ?? 0) || have > ((int?)s["max"] ?? 99)) r.Fail("the player holds " + have + " cards");
                        break;
                    }
                case "minute_hand":   // the clock's minute hand opacity: {"visible": true|false} (hidden at speed 4-5 after a 200 ms fade)
                    {
                        bool want = (bool?)s["visible"] ?? true; float a = root.Hud.MinuteHandAlpha;
                        r.Detail = "minute hand alpha " + a.ToString("0.00", CultureInfo.InvariantCulture);
                        if (want ? a < 0.99f : a > 0.01f) r.Fail("minute hand alpha " + a + ", expected " + (want ? "1" : "0"));
                        break;
                    }
                default: r.Fail("unknown assert '" + what + "'"); break;
            }
        }

        /// <summary>A card of the player's offer: {"card": id} or {"index": n} (default 0).</summary>
        string OfferCard(JObject s)
        {
            if (s["card"] != null) return (string)s["card"];
            var o = Legacy.OfferOf(root.Sim.State, root.Sim.State.PlayerCountry);
            int k = (int?)s["index"] ?? 0;
            return o != null && k < o.Cards.Count ? o.Cards[k] : null;
        }

        // ------------------------------------------------------------------ reference resolving

        int Country(JToken t)
        {
            var cs = root.Sim.State.Countries;
            if (t == null) throw new Exception("country missing");
            if (t.Type == JTokenType.Integer) { int i = (int)t; if (i < 0 || i >= cs.Count) throw new Exception("bad country index " + i); return i; }
            string tag = (string)t;
            for (int i = 0; i < cs.Count; i++) if (cs[i].Tag == tag) return i;
            throw new Exception("unknown country '" + tag + "'");
        }

        int RegionIndex(JToken t)
        {
            var rs = root.Sim.State.Regions;
            if (t.Type == JTokenType.Integer) return (int)t;
            string id = (string)t;
            for (int i = 0; i < rs.Count; i++) if (rs[i].Id == id) return i;
            throw new Exception("unknown region '" + id + "'");
        }

        int Tile(JToken t)
        {
            if (t == null) throw new Exception("tile missing");
            var st = root.Sim.State;
            if (t.Type == JTokenType.Integer)
            {
                int i = (int)t;
                if (i < 0 || i >= st.Tiles.Length) throw new Exception("bad tile " + i);
                return i;
            }
            string s = (string)t;
            foreach (var reg in st.Regions) if (reg.Id == s) return reg.CityTile;
            foreach (var c in st.Countries) if (c.Tag == s && c.CapitalRegion >= 0) return st.Regions[c.CapitalRegion].CityTile;
            throw new Exception("cannot resolve tile '" + s + "'");
        }

        // ------------------------------------------------------------------ report + exit

        void Finish()
        {
            if (finished) return;
            finished = true;
            int exit = 0;
            var failures = new JArray();
            // GameHud shows a red "Data loading error" panel for this; it is a failure even if nothing was logged
            if (root != null && !string.IsNullOrEmpty(root.LoadError)) { exit = 1; failures.Add("GameRoot.LoadError: '" + root.LoadError + "'"); }
            foreach (var r in results) if (!r.Ok) { exit = 1; failures.Add("step " + r.Index + " " + r.Op + ": " + r.Detail); }
            var errs = new JArray();
            lock (logLock)
            {
                foreach (var e in logErrors)
                {
                    exit = 1;
                    errs.Add(new JObject { ["type"] = e.Type, ["count"] = e.Count, ["message"] = e.Message, ["stack"] = e.Stack });
                    failures.Add(e.Type + " x" + e.Count + ": " + e.Message);
                }
            }
            var steps = new JArray();
            foreach (var r in results) steps.Add(new JObject { ["i"] = r.Index, ["op"] = r.Op, ["ok"] = r.Ok, ["ms"] = r.Ms, ["detail"] = r.Detail });
            var report = new JObject
            {
                ["script"] = scriptPath,
                ["name"] = (string)script["name"] ?? Path.GetFileNameWithoutExtension(scriptPath ?? ""),
                ["result"] = exit == 0 ? "PASS" : "FAIL",
                ["exitCode"] = exit,
                ["startedUtc"] = startedUtc.ToString("o"),
                ["durationSec"] = Math.Round(Time.realtimeSinceStartup - startTime, 1),
                ["mode"] = Application.isEditor ? "editor" : "player",
                ["unity"] = Application.unityVersion,
                ["resolution"] = Screen.width + "x" + Screen.height,
                ["date"] = root != null && root.Sim != null ? root.Sim.State.Date.ToString() : null,
                ["tick"] = root != null && root.Sim != null ? (long?)root.Sim.State.Tick : null,
                ["warnings"] = warnings,
                ["commandErrors"] = new JArray(commandErrors),
                ["failures"] = failures,
                ["logErrors"] = errs,
                ["screenshots"] = new JArray(screenshots),
                ["perf"] = new JArray(perfLines),
                ["steps"] = steps,
            };
            try
            {
                File.WriteAllText(Path.Combine(outDir, "report.json"), report.ToString(Formatting.Indented), new UTF8Encoding(false));
                lock (logLock) File.WriteAllText(Path.Combine(outDir, "game_log.txt"), logText.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e) { Debug.LogWarning("autotest: cannot write report: " + e.Message); exit = 1; }
            Debug.Log("[autotest] " + report["result"] + " exit " + exit + " -> " + outDir);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(exit);
#else
            Application.Quit(exit);
#endif
        }
    }
}
