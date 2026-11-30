using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using GS.Core;
using Newtonsoft.Json;

// Front-quality report: how clean are the front lines? Measures pockets ("holes": small patches held by one side inside the other's
// territory), isolated divisions (no chain of own-controlled tiles to a supply source) and the number of disconnected pieces of a front.
// Usage:  dotnet run -c Release --project Tools/headless/FrontQuality.csproj -- [seeds=5] [years=5] [humanDays=365] [humanSeeds=3]
// Or:     bash Tools/headless/run_tests.sh frontquality [seeds] [years] [humanDays] [humanSeeds]
// Output: Tools/headless/out/frontquality_report.md and Tools/headless/out/frontquality_summary.json.
// If Tools/headless/frontquality_baseline.json exists (summary of a run before the front fixes) the report adds a before/after table.
// The tool only READS the simulation (its own flood fills, no Core cache), so the same numbers are comparable before and after a rule change.
public static class FrontQualityReport
{
    const int PocketMaxTiles = 4;   // a pocket = connected same-controller component of at most this many tiles, fully enclosed by ONE enemy controller

    // ------------------------------------------------------------------------------------------------ metrics of one game
    sealed class M
    {
        public string Group, Label; public int Days; public int WarDays;
        public int PocketAppear, Pocket1Appear, PocketMaxLife, PocketOwnLand, PocketTaken, PocketMixed; public int LongTooBig, LongCity, LongSource, LongOther; public List<string> LongOtherWho = new List<string>(); public string IsoWho = "", PocketWho = ""; public long PocketDays, PocketTileDays;
        public long IsoOwnDays, IsoOwnBigDays, IsoForeignDays, IsoSiegeDays, IsoSiegeHexDays, IsoSiegeIdleDays, UnitDaysAll, UnitDaysWar; public int IsoDivisions, IsoMaxStreak;
        public long FrontDays, FrontPieces, FrontMultiDays; public int FrontMaxPieces;
        public int TileChanges, UnitsLost, Rejected, Wars; public string Note = "";
        public int RetreatsAuto, RetreatsManual, RetreatsDone, RetreatsAborted; public long RetreatDays, RetreatWantedDays, RetreatNoWayDays, ClosedLongDays, ClosedLongRetreatingDays, ClosedLongExemptDays;   // retreat mode (Retreat.cs): started by the AI / auto-cover, started by hand, finished, given up; division-days spent retreating
        public double Months { get { return Days / 30.4; } }
    }

    sealed class Tracker
    {
        public int[] Seen, Flood, Conn; public int SeenStamp, FloodStamp, ConnStamp;
        public Dictionary<int, int> PrevStart = new Dictionary<int, int>(), PrevCtrl = new Dictionary<int, int>();
        public Dictionary<int, int> IsoStreak = new Dictionary<int, int>(); public HashSet<int> IsoEver = new HashSet<int>();
        public Queue<int> Queue = new Queue<int>();
    }

    static readonly string[] HumanTags = { "FOR", "SAN", "OPA", "LAT", "TAR", "SAA", "IST", "VAL" };
    static readonly string[] Variants = { "idle", "autoplan", "march" };

    public static int Main(string[] args)
    {
        int seeds = args.Length > 0 ? int.Parse(args[0]) : 5;
        int years = args.Length > 1 ? int.Parse(args[1]) : 5;
        int humanDays = args.Length > 2 ? int.Parse(args[2]) : 365;
        int humanSeeds = args.Length > 3 ? int.Parse(args[3]) : 3;
        string data = Environment.GetEnvironmentVariable("GS_DATA") ?? "Assets/StreamingAssets/Data";
        string outDir = Path.Combine("Tools", "headless", "out"); Directory.CreateDirectory(outDir);
        var db = DataLoader.LoadDatabase(data);
        // GS_NO_RETREAT=1: the same games with retreat mode switched off (no division ever meets a start condition), for before/after numbers on the same code
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GS_RETREAT_STEPS"))) { db.Rules.RetreatMaxSteps = int.Parse(Environment.GetEnvironmentVariable("GS_RETREAT_STEPS")); Console.WriteLine("[frontquality] retreatMaxSteps = " + db.Rules.RetreatMaxSteps); }
        if (Environment.GetEnvironmentVariable("GS_NO_RETREAT") == "1") { db.Rules.RetreatOrgThreshold = 0; db.Rules.RetreatCutoffDays = 1000000; db.Rules.RetreatSiegeDays = 1000000; Console.WriteLine("[frontquality] retreat mode OFF"); }
        MapData map; var sc = DataLoader.LoadScenario(data, "zemlya", out map);
        ulong baseSeed = sc.Seed;
        var runs = new List<M>();
        var sw = Stopwatch.StartNew();

        for (int i = 0; i < seeds; i++)
        {
            sc.Seed = baseSeed + (ulong)i * 7919UL;
            Console.WriteLine("[frontquality] all-AI seed " + i + " (" + years + " years) ...");
            runs.Add(Play(db, sc, map, "all-AI", "seed " + i, years * 365, null));
        }
        for (int i = 0; i < humanSeeds; i++)
        {
            sc.Seed = baseSeed + (ulong)i * 7919UL;
            foreach (string tag in HumanTags)
                foreach (string variant in Variants)
                {
                    Console.WriteLine("[frontquality] human " + tag + " / " + variant + ", seed " + i + " (" + humanDays + " days) ...");
                    var m = Play(db, sc, map, "human-" + variant, tag + " seed " + i, humanDays, new Human { Tag = tag, Variant = variant });
                    if (m != null) runs.Add(m); else Console.WriteLine("[frontquality]   skipped: " + tag + " has no attackable neighbour");
                }
        }
        sc.Seed = baseSeed;
        Console.WriteLine("[frontquality] simulated in " + (sw.ElapsedMilliseconds / 1000) + " s");

        var summary = Summarize(runs);
        string baselinePath = Path.Combine("Tools", "headless", "frontquality_baseline.json");
        Dictionary<string, Dictionary<string, double>> baseline = null;
        if (File.Exists(baselinePath)) baseline = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, double>>>(File.ReadAllText(baselinePath));

        File.WriteAllText(Path.Combine(outDir, "frontquality_summary.json"), JsonConvert.SerializeObject(summary, Formatting.Indented), new UTF8Encoding(false));
        string report = Render(runs, summary, baseline, seeds, years, humanDays, humanSeeds, baseSeed);
        string path = Path.Combine(outDir, "frontquality_report.md");
        File.WriteAllText(path, report, new UTF8Encoding(false));
        Console.WriteLine("[frontquality] wrote " + path);
        foreach (var g in summary.Keys) Console.WriteLine("[frontquality] " + g + ": pockets/game-month " + summary[g]["pocketAppearPerMonth"].ToString("0.00")
            + ", max pocket life " + summary[g]["pocketMaxLife"] + " d, isolated division-days/game " + (summary[g]["isoOwnDaysPerGame"] + summary[g]["isoForeignDaysPerGame"]).ToString("0")
            + ", mean front pieces " + summary[g]["frontPiecesMean"].ToString("0.00"));
        return 0;
    }

    // ------------------------------------------------------------------------------------------------ one game
    sealed class Human { public string Tag, Variant; public int Index = -1, Target = -1, TargetCity = -1; }

    static M Play(Database db, ScenarioDef sc, MapData map, string group, string label, int days, Human human)
    {
        var st = ScenarioBuilder.Build(db, sc, map);
        var sim = ScenarioBuilder.StartGame(db, st, sc);
        var m = new M { Group = group, Label = label, Days = days };
        var tr = new Tracker();
        int n = st.Countries.Count;
        if (human != null)
        {
            int ci;
            if (!sim.Cache.CountryByTag.TryGetValue(human.Tag, out ci)) return null;
            human.Index = ci;
            var c = st.Countries[ci];
            st.PlayerCountry = ci; c.IsAI = false; c.AutoCover = false;
            if (c.PoliticalPower < 100 * Fx.One) c.PoliticalPower = 100 * Fx.One;
            // the weakest neighbour (army power, ties by index) that can be attacked
            var cand = DiplomacySystem.Neighbors(sim, ci).Where(x => st.Countries[x].Alive && !sim.Allied(ci, x)).OrderBy(x => ArmyPower(sim, x)).ThenBy(x => x).ToList();
            foreach (int t in cand)
                if (sim.ExecuteNow(new DeclareWarCommand { CountryIndex = ci, Target = t, Reason = "frontquality:scripted" }) == null) { human.Target = t; break; }
            if (human.Target < 0) { m.Note = "no attackable neighbour"; return null; }
            m.Label = c.Tag + " -> " + st.Countries[human.Target].Tag + ", seed " + label.Substring(label.LastIndexOf(' ') + 1);
            m.Wars++;
            // march target: the enemy capital city tile if some own division can walk there, else the nearest enemy region city that can be reached
            var first = st.Units.FirstOrDefault(u => u.Owner == ci);
            var cities = new List<int>();
            var cap = st.Countries[human.Target].CapitalRegion;
            if (cap >= 0 && st.Regions[cap].CityTile >= 0) cities.Add(st.Regions[cap].CityTile);
            if (first != null)
                cities.AddRange(st.Regions.Where(r => r.Owner == human.Target && r.CityTile >= 0 && !cities.Contains(r.CityTile)).Select(r => r.CityTile)
                    .OrderBy(x => sim.Graph.Distance(first.Tile, x)).ThenBy(x => x));
            foreach (int ct in cities)
                if (first != null && sim.Paths.FindPath(ci, first.Tile, ct) != null) { human.TargetCity = ct; break; }
        }

        for (int d = 0; d < days; d++)
        {
            if (human != null && human.Variant == "march" && human.TargetCity >= 0 && d % 10 == 0) March(sim, human, m);
            sim.Tick();
            if (human != null && human.Variant == "autoplan" && (st.Tick - 1 + human.Index) % 2 == 0) FrontSystem.AutoPlan(sim, st.Countries[human.Index]);
            foreach (var ev in sim.Events)
            {
                if (ev.Type == SimEventType.TileControllerChanged) m.TileChanges++;
                else if (ev.Type == SimEventType.UnitDestroyed) m.UnitsLost++;
                else if (ev.Type == SimEventType.Message && ev.Text != null && ev.Text.StartsWith("retreat:"))
                {
                    if (ev.Text.StartsWith("retreat:auto")) m.RetreatsAuto++; else if (ev.Text.StartsWith("retreat:manual")) m.RetreatsManual++;
                    else if (ev.Text == "retreat:done") m.RetreatsDone++; else if (ev.Text == "retreat:abort") m.RetreatsAborted++;
                }
                else if (ev.Type == SimEventType.WarDeclared && (ev.Text == null || !ev.Text.StartsWith("joined"))) m.Wars++;
            }
            foreach (var ru in st.Units)
            {
                if (ru.Retreating) m.RetreatDays++;
                else if (Retreat.Need(sim, ru) != null) { m.RetreatWantedDays++; if (Retreat.FindPath(sim, ru) == null) m.RetreatNoWayDays++; }   // meets a condition but nothing started: no way home within retreatMaxSteps
                if (ru.ClosedRegionDays > sim.Db.Rules.RetreatSiegeDays)   // long stays in a closed big-city region: retreating now / exempt (siege or attack order) / others
                {
                    m.ClosedLongDays++;
                    if (ru.Retreating) m.ClosedLongRetreatingDays++; else if (Retreat.Need(sim, ru) == null) m.ClosedLongExemptDays++;
                }
            }
            Sample(sim, m, tr, d);
        }
        return m;
    }

    /// <summary>A human who keeps clicking "move there": every 10 days all idle divisions are sent to the enemy capital's city tile.</summary>
    static void March(Simulation sim, Human h, M m)
    {
        var ids = new List<int>();
        foreach (var u in sim.State.Units) if (u.Owner == h.Index && u.Path.Count == 0 && u.BattleId == 0 && u.TrainingDays == 0) ids.Add(u.Id);
        if (ids.Count == 0) return;
        if (sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = h.Index, UnitIds = ids, TargetTile = h.TargetCity }) != null) { m.Rejected++; return; }
        int walking = 0; foreach (var u in sim.State.Units) if (ids.Contains(u.Id) && u.Path.Count > 0) walking++;
        if (walking == 0 && !m.Note.Contains("no path")) m.Note += "march: an order produced no path; ";
    }

    static int ArmyPower(Simulation sim, int country)
    {
        long p = 0;
        foreach (var u in sim.State.Units) if (u.Owner == country) { var st = Divisions.StatsOf(sim, u); p += Fx.Mul(st.Attack, Fx.Div(u.Strength, st.MaxStrength)); }
        return (int)(p / Fx.One) + 1;
    }

    // ------------------------------------------------------------------------------------------------ daily sampling
    static void Sample(Simulation sim, M m, Tracker tr, int day)
    {
        var s = sim.State; int n = s.Tiles.Length, nc = s.Countries.Count;
        var war = new bool[nc, nc]; var ally = new bool[nc, nc]; var atWar = new bool[nc];
        foreach (var w in s.Wars)
            foreach (int a in w.Attackers) foreach (int b in w.Defenders) { war[a, b] = true; war[b, a] = true; atWar[a] = true; atWar[b] = true; }
        foreach (var al in s.Alliances) foreach (int a in al) foreach (int b in al) if (a != b) ally[a, b] = true;
        bool any = false; for (int i = 0; i < nc; i++) if (atWar[i]) any = true;
        if (any) m.WarDays++;
        if (tr.Seen == null) { tr.Seen = new int[n]; tr.Flood = new int[n]; tr.Conn = new int[n]; }

        SamplePockets(sim, m, tr, day, war);
        SampleIsolation(sim, m, tr, war, ally, atWar);

        FrontSystem.EnsureFresh(sim);
        foreach (var f in s.Fronts)
        {
            List<List<int>> segs;
            if (!sim.Cache.Segments.TryGetValue(f.Id, out segs) || segs.Count == 0) continue;
            m.FrontDays++; m.FrontPieces += segs.Count;
            if (segs.Count > 1) m.FrontMultiDays++;
            if (segs.Count > m.FrontMaxPieces) m.FrontMaxPieces = segs.Count;
        }
    }

    static bool Land(Simulation sim, int tile)
    {
        var t = sim.Db.Terrains[sim.State.Tiles[tile].Terrain];
        return t.Passable && !t.IsWater;
    }

    // Pockets: connected components (same controller, <= PocketMaxTiles) whose every land neighbour outside the component has the
    // SAME other controller, and the two are at war (peacetime exclaves of the map are not a front problem).
    static void SamplePockets(Simulation sim, M m, Tracker tr, int day, bool[,] war)
    {
        var s = sim.State; var g = sim.Graph; int n = s.Tiles.Length;
        tr.SeenStamp++;
        var curStart = new Dictionary<int, int>(); var curCtrl = new Dictionary<int, int>();
        var comp = new List<int>();
        for (int t = 0; t < n; t++)
        {
            int c = s.Tiles[t].Controller;
            if (c < 0 || tr.Seen[t] == tr.SeenStamp) continue;
            bool cand = false;
            for (int d = 0; d < TileGraph.MaxDegree; d++)
            {
                int nb = g.Neighbor(t, d); if (nb < 0) continue;
                int o = s.Tiles[nb].Controller;
                if (o >= 0 && o != c && war[c, o]) { cand = true; break; }
            }
            if (!cand) continue;

            tr.FloodStamp++; comp.Clear(); comp.Add(t); tr.Flood[t] = tr.FloodStamp; bool big = false;
            for (int i = 0; i < comp.Count && !big; i++)
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = g.Neighbor(comp[i], d);
                    if (nb < 0 || tr.Flood[nb] == tr.FloodStamp || s.Tiles[nb].Controller != c) continue;
                    tr.Flood[nb] = tr.FloodStamp; comp.Add(nb);
                    if (comp.Count > PocketMaxTiles) { big = true; break; }
                }
            foreach (int x in comp) tr.Seen[x] = tr.SeenStamp;
            if (big) continue;

            int enemy = -2; bool ok = true;
            foreach (int x in comp)
            {
                for (int d = 0; d < TileGraph.MaxDegree && ok; d++)
                {
                    int nb = g.Neighbor(x, d);
                    if (nb < 0 || tr.Flood[nb] == tr.FloodStamp || !Land(sim, nb)) continue;
                    int o = s.Tiles[nb].Controller;
                    if (enemy == -2) enemy = o; else if (enemy != o) ok = false;
                }
                if (!ok) break;
            }
            if (!ok || enemy < 0 || enemy == c || !war[c, enemy]) continue;

            // a pocket that was already there yesterday (same controller, shares a tile) keeps its start day
            int start = int.MaxValue;
            foreach (int x in comp) { int ps, pc; if (tr.PrevStart.TryGetValue(x, out ps) && tr.PrevCtrl.TryGetValue(x, out pc) && pc == c && ps < start) start = ps; }
            if (start == int.MaxValue)
            {
                start = day; m.PocketAppear++; if (comp.Count == 1) m.Pocket1Appear++;
                int own = 0; foreach (int x in comp) if (s.Tiles[x].Owner == c) own++;
                if (own == comp.Count) m.PocketOwnLand++; else if (own == 0) m.PocketTaken++; else m.PocketMixed++;
            }
            foreach (int x in comp) { curStart[x] = start; curCtrl[x] = c; }
            m.PocketDays++; m.PocketTileDays += comp.Count;
            if (day - start + 1 == 15) ClassifyOld(sim, m, comp, c);
            if (day - start + 1 > m.PocketMaxLife) { m.PocketMaxLife = day - start + 1; m.PocketWho = DescribePocket(sim, comp, c, enemy); }
        }
        tr.PrevStart = curStart; tr.PrevCtrl = curCtrl;
    }

    static string DescribePocket(Simulation sim, List<int> comp, int c, int enemy)
    {
        var s = sim.State; var cs = s.Countries[c];
        var what = new List<string>();
        foreach (int x in comp)
        {
            int ri = s.Tiles[x].Region;
            if (ri >= 0 && s.Regions[ri].BigCity && s.Regions[ri].CityTile == x) what.Add("big-city hex");
            if (ri >= 0 && s.Regions[ri].CityTile == x) what.Add(cs.CapitalRegion == ri ? "capital city" : "city");
            foreach (var sp in s.SupplyPoints) if (sp.Tile == x) what.Add("supply point" + (sp.DaysLeft > 0 ? " (building)" : ""));
        }
        int units = 0; foreach (int x in comp) units += sim.Cache.UnitsAt(x).Count;
        return cs.Tag + " " + comp.Count + " tile(s) enclosed by " + s.Countries[enemy].Tag + ", " + (what.Count == 0 ? "nothing special on it" : string.Join(", ", what)) + ", inNetwork=" + sim.Cache.InNetwork(c, comp[0]) + ", divisions=" + units + ", day " + s.Tick;
    }

    // A pocket that is still there after 14 days should have collapsed (EnclaveSystem): say why it did not (only meaningful once the enclave rule exists).
    static void ClassifyOld(Simulation sim, M m, List<int> comp, int c)
    {
        var s = sim.State;
        if (comp.Count > sim.Db.Rules.EnclaveMaxTiles) { m.LongTooBig++; return; }
        foreach (int x in comp)
        {
            int ri = s.Tiles[x].Region;
            if (ri >= 0 && s.Regions[ri].BigCity && s.Regions[ri].CityTile == x) { m.LongCity++; return; }
        }
        var cs = s.Countries[c];
        if (cs.CapitalRegion >= 0 && comp.Contains(s.Regions[cs.CapitalRegion].CityTile)) { m.LongSource++; return; }
        foreach (var sp in s.SupplyPoints) if (sp.Owner == c && sp.DaysLeft <= 0 && comp.Contains(sp.Tile)) { m.LongSource++; return; }
        m.LongOther++;
        if (m.LongOtherWho.Count < 3)
        {
            var en = new List<string>(); foreach (int x in comp) for (int d = 0; d < TileGraph.MaxDegree; d++) { int nb = sim.Graph.Neighbor(x, d); if (nb >= 0 && !comp.Contains(nb)) { int o = s.Tiles[nb].Controller; string t = o >= 0 ? s.Countries[o].Tag : "-"; if (!en.Contains(t)) en.Add(t); } }
            bool anySource = cs.CapitalRegion >= 0 && s.Tiles[s.Regions[cs.CapitalRegion].CityTile].Controller == c;
            foreach (var sp in s.SupplyPoints) if (sp.Owner == c && sp.DaysLeft <= 0 && s.Tiles[sp.Tile].Controller == c) anySource = true;
            m.LongOtherWho.Add(cs.Tag + " tiles " + string.Join(",", comp) + " surrounded by " + string.Join("+", en) + ", inNetwork=" + sim.Cache.InNetwork(c, comp[0]) + ", countryHasSource=" + anySource + ", day " + s.Tick + ", timers=" + string.Join(",", comp.Select(x => { var tt = s.EnclaveTimers.FirstOrDefault(e => e.Tile == x); return tt == null ? "none" : tt.Days.ToString(); })) + ", units=" + comp.Sum(x => sim.Cache.UnitsAt(x).Count) + ", owners=" + string.Join(",", comp.Select(x => s.Tiles[x].Owner)) + ", regionsBig=" + string.Join(",", comp.Select(x => s.Tiles[x].Region >= 0 && s.Regions[s.Tiles[x].Region].BigCity)));
        }
    }

    // Isolated divisions (countries at war only): the division's tile is not reachable from the country's supply sources (capital city tile
    // and finished supply points it controls) through tiles controlled by the country or an ally. Split into "on an own-controlled tile that is cut off"
    // and "on a tile controlled by somebody else" (a division standing in enemy land, e.g. next to a besieged big city).
    static void SampleIsolation(Simulation sim, M m, Tracker tr, bool[,] war, bool[,] ally, bool[] atWar)
    {
        var s = sim.State; var g = sim.Graph;
        var todayIso = new HashSet<int>();
        foreach (var u in s.Units) { m.UnitDaysAll++; if (atWar[u.Owner]) m.UnitDaysWar++; }
        for (int ci = 0; ci < s.Countries.Count; ci++)
        {
            var c = s.Countries[ci];
            if (!c.Alive || !atWar[ci]) continue;
            bool hasUnits = false; foreach (var u in s.Units) if (u.Owner == ci) { hasUnits = true; break; }
            if (!hasUnits) continue;
            tr.ConnStamp++; var q = tr.Queue; q.Clear();
            if (c.CapitalRegion >= 0)
            {
                int ct = s.Regions[c.CapitalRegion].CityTile;
                if (ct >= 0 && s.Tiles[ct].Controller == ci) { tr.Conn[ct] = tr.ConnStamp; q.Enqueue(ct); }
            }
            foreach (var sp in s.SupplyPoints)
                if (sp.Owner == ci && sp.DaysLeft <= 0 && s.Tiles[sp.Tile].Controller == ci && tr.Conn[sp.Tile] != tr.ConnStamp) { tr.Conn[sp.Tile] = tr.ConnStamp; q.Enqueue(sp.Tile); }
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = g.Neighbor(cur, d);
                    if (nb < 0 || tr.Conn[nb] == tr.ConnStamp) continue;
                    int o = s.Tiles[nb].Controller;
                    if (o != ci && !(o >= 0 && ally[ci, o])) continue;
                    tr.Conn[nb] = tr.ConnStamp; q.Enqueue(nb);
                }
            }
            foreach (var u in s.Units)
            {
                if (u.Owner != ci || tr.Conn[u.Tile] == tr.ConnStamp) continue;
                int o = s.Tiles[u.Tile].Controller;
                if (o == ci || (o >= 0 && ally[ci, o]))
                {
                    m.IsoOwnDays++;
                    if (GroupBigger(sim, u.Tile, ci, sim.Db.Rules.EnclaveMaxTiles)) m.IsoOwnBigDays++;   // a cut-off group the enclave rule does not cover
                }
                else if (InBigCityRegion(sim, u.Tile, o))   // walking around a big city: the big-city rule lets divisions stand there
                {
                    m.IsoSiegeDays++;
                    int rg = s.Tiles[u.Tile].Region;
                    if (s.Regions[rg].CityTile == u.Tile) m.IsoSiegeHexDays++;   // on the city hex itself: a real siege
                    else if (u.Direction == 0 || u.Path.Count == 0) m.IsoSiegeIdleDays++;   // on a shielded tile with no direction or no order: stranded rather than sieging
                }
                else m.IsoForeignDays++;
                todayIso.Add(u.Id);
                int k; tr.IsoStreak.TryGetValue(u.Id, out k); tr.IsoStreak[u.Id] = ++k;
                if (k > m.IsoMaxStreak) { m.IsoMaxStreak = k; m.IsoWho = Describe(sim, u, o); }
                if (tr.IsoEver.Add(u.Id)) m.IsoDivisions++;
            }
        }
        foreach (int id in tr.IsoStreak.Keys.ToList()) if (!todayIso.Contains(id)) tr.IsoStreak.Remove(id);
    }

    static bool GroupBigger(Simulation sim, int tile, int ctrl, int limit)
    {
        var s = sim.State; var seen = new HashSet<int> { tile }; var q = new List<int> { tile };
        for (int i = 0; i < q.Count; i++)
            for (int d = 0; d < TileGraph.MaxDegree; d++)
            {
                int nb = sim.Graph.Neighbor(q[i], d);
                if (nb < 0 || s.Tiles[nb].Controller != ctrl || !seen.Add(nb)) continue;
                q.Add(nb); if (q.Count > limit) return true;
            }
        return false;
    }

    // the city hex of a big city, or a tile of its region shielded by the city holder (the big-city rule: not captured while the city holds)
    static bool InBigCityRegion(Simulation sim, int tile, int ctrl)
    {
        var s = sim.State; int ri = s.Tiles[tile].Region;
        if (ri < 0 || !s.Regions[ri].BigCity || s.Regions[ri].CityTile < 0) return false;
        return tile == s.Regions[ri].CityTile || s.Tiles[s.Regions[ri].CityTile].Controller == ctrl;
    }

    static string Describe(Simulation sim, UnitState u, int ctrl)
    {
        var s = sim.State; int ri = s.Tiles[u.Tile].Region;
        string region = ri >= 0 ? s.Regions[ri].Id + (s.Regions[ri].BigCity ? (s.Regions[ri].CityTile == u.Tile ? " big-city hex" : " big-city region") : "") : "-";
        int owner = s.Tiles[u.Tile].Owner;
        return s.Countries[u.Owner].Tag + " div#" + u.Id + " on tile " + u.Tile + " (region " + region + ", owner " + (owner >= 0 ? s.Countries[owner].Tag : "-") + ", held by " + (ctrl >= 0 ? s.Countries[ctrl].Tag : "-")
            + "), day " + s.Tick + ", supplied=" + u.Supplied + ", order=" + u.Path.Count + ", battle=" + (u.BattleId != 0) + ", cutOffDays=" + u.CutOffDays
            + ", retreat[" + (u.Retreating ? "walking" : "no") + ", need=" + (Retreat.Need(sim, u) ?? "-") + ", way=" + (Retreat.FindPath(sim, u) != null ? "yes" : "no") + ", closedDays=" + u.ClosedRegionDays + ", strandedDays=" + u.StrandedDays + ", dir=" + u.Direction + "]";
    }

    // ------------------------------------------------------------------------------------------------ aggregation
    static Dictionary<string, Dictionary<string, double>> Summarize(List<M> runs)
    {
        var res = new Dictionary<string, Dictionary<string, double>>();
        foreach (var grp in runs.GroupBy(r => r.Group))
        {
            var l = grp.ToList(); double games = l.Count;
            double days = l.Sum(r => (double)r.Days), months = l.Sum(r => r.Months);
            var d = new Dictionary<string, double>();
            d["games"] = games; d["gameDays"] = days;
            d["pocketAppearPerMonth"] = l.Sum(r => (double)r.PocketAppear) / months;
            d["pocket1AppearPerMonth"] = l.Sum(r => (double)r.Pocket1Appear) / months;
            d["pocketOwnLandPerMonth"] = l.Sum(r => (double)r.PocketOwnLand) / months;
            d["pocketTakenPerMonth"] = l.Sum(r => (double)r.PocketTaken) / months;
            d["pocketMixedPerMonth"] = l.Sum(r => (double)r.PocketMixed) / months;
            d["pocketDaysPerGame"] = l.Sum(r => (double)r.PocketDays) / games;
            d["pocketsPerDay"] = l.Sum(r => (double)r.PocketDays) / days;
            d["pocketMaxLife"] = l.Max(r => r.PocketMaxLife);
            d["longTooBig"] = l.Sum(r => (double)r.LongTooBig) / months;
            d["longCity"] = l.Sum(r => (double)r.LongCity) / months;
            d["longSource"] = l.Sum(r => (double)r.LongSource) / months;
            d["longOther"] = l.Sum(r => (double)r.LongOther) / months;
            d["isoOwnDaysPerGame"] = l.Sum(r => (double)r.IsoOwnDays) / games;
            d["isoForeignDaysPerGame"] = l.Sum(r => (double)r.IsoForeignDays) / games;
            d["isoOwnBigDaysPerGame"] = l.Sum(r => (double)r.IsoOwnBigDays) / games;
            d["isoSiegeDaysPerGame"] = l.Sum(r => (double)r.IsoSiegeDays) / games;
            d["isoSiegeHexDaysPerGame"] = l.Sum(r => (double)r.IsoSiegeHexDays) / games; d["isoSiegeIdleDaysPerGame"] = l.Sum(r => (double)r.IsoSiegeIdleDays) / games;
            d["isoForeignAllPerGame"] = l.Sum(r => (double)(r.IsoForeignDays + r.IsoSiegeDays)) / games;   // what the baseline called "on a tile held by someone else"
            d["isoDivisionsPerGame"] = l.Sum(r => (double)r.IsoDivisions) / games;
            d["isoMaxStreak"] = l.Max(r => r.IsoMaxStreak);
            double uw = l.Sum(r => (double)r.UnitDaysWar);
            d["isoShareOfWarUnitDays"] = uw == 0 ? 0 : l.Sum(r => (double)(r.IsoOwnDays + r.IsoForeignDays + r.IsoSiegeDays)) / uw;
            double fd = l.Sum(r => (double)r.FrontDays);
            d["frontPiecesMean"] = fd == 0 ? 0 : l.Sum(r => (double)r.FrontPieces) / fd;
            d["frontMultiShare"] = fd == 0 ? 0 : l.Sum(r => (double)r.FrontMultiDays) / fd;
            d["frontMaxPieces"] = l.Max(r => r.FrontMaxPieces);
            d["tileChangesPerGame"] = l.Sum(r => (double)r.TileChanges) / games;
            d["unitsLostPerGame"] = l.Sum(r => (double)r.UnitsLost) / games;
            d["ordersRejectedPerGame"] = l.Sum(r => (double)r.Rejected) / games;
            d["retreatsAutoPerGame"] = l.Sum(r => (double)r.RetreatsAuto) / games; d["retreatsManualPerGame"] = l.Sum(r => (double)r.RetreatsManual) / games;
            d["retreatsDonePerGame"] = l.Sum(r => (double)r.RetreatsDone) / games; d["retreatsAbortedPerGame"] = l.Sum(r => (double)r.RetreatsAborted) / games;
            d["retreatDaysPerGame"] = l.Sum(r => (double)r.RetreatDays) / games;
            d["closedLongPerGame"] = l.Sum(r => (double)r.ClosedLongDays) / games; d["closedLongRetreatingPerGame"] = l.Sum(r => (double)r.ClosedLongRetreatingDays) / games; d["closedLongExemptPerGame"] = l.Sum(r => (double)r.ClosedLongExemptDays) / games;
            d["retreatWantedDaysPerGame"] = l.Sum(r => (double)r.RetreatWantedDays) / games; d["retreatNoWayDaysPerGame"] = l.Sum(r => (double)r.RetreatNoWayDays) / games;
            res[grp.Key] = d;
        }
        return res;
    }

    static readonly string[][] SummaryRows =
    {
        new[] { "games", "games" }, new[] { "gameDays", "game days" },
        new[] { "pocketAppearPerMonth", "pockets appearing per game-month" }, new[] { "pocket1AppearPerMonth", "  of them single-tile" }, new[] { "pocketOwnLandPerMonth", "  of them made only of the pocket holder's own land (cut off by an enemy advance)" },
        new[] { "pocketTakenPerMonth", "  of them made only of captured enemy tiles (a salient tip cut off)" }, new[] { "pocketMixedPerMonth", "  of them mixed" },
        new[] { "pocketsPerDay", "pockets present on an average day" }, new[] { "pocketMaxLife", "longest pocket lifetime (days)" },
        new[] { "longTooBig", "pockets still there after 14 days per game-month, by reason: bigger than enclaveMaxTiles" }, new[] { "longCity", "  contains a big-city hex (sieges decide)" },
        new[] { "longSource", "  contains a supply source (capital, finished supply point)" }, new[] { "longOther", "  other (the enclave rule should have taken them)" },
        new[] { "isoOwnDaysPerGame", "isolated division-days per game: on an own tile that is cut off" },
        new[] { "isoOwnBigDaysPerGame", "  of them in a cut-off group bigger than enclaveMaxTiles (no rule covers these)" },
        new[] { "isoForeignDaysPerGame", "isolated division-days per game: on enemy-held ground outside big-city regions (a column that outran its supply)" },
        new[] { "isoForeignAllPerGame", "isolated division-days per game: on any tile held by someone else (the two above together)" }, new[] { "isoSiegeDaysPerGame", "isolated division-days per game: in a big-city region or on its city hex (sieges; allowed by the big-city rule)" },
        new[] { "isoSiegeHexDaysPerGame", "  of them on the city hex itself (a siege)" }, new[] { "isoSiegeIdleDaysPerGame", "  of them on a shielded tile without a direction or an order (stranded)" },
        new[] { "isoDivisionsPerGame", "distinct isolated divisions per game" }, new[] { "isoMaxStreak", "longest isolation of one division (days)" },
        new[] { "isoShareOfWarUnitDays", "isolated share of division-days at war" },
        new[] { "frontPiecesMean", "mean pieces of the own border line per front" }, new[] { "frontMultiShare", "share of front-days with more than one piece" },
        new[] { "frontMaxPieces", "most pieces on one front" },
        new[] { "tileChangesPerGame", "tile controller changes per game (activity)" }, new[] { "unitsLostPerGame", "divisions destroyed per game" },
        new[] { "ordersRejectedPerGame", "human orders rejected per game (march)" },
        new[] { "retreatsAutoPerGame", "retreats started per game by the AI / auto-cover" }, new[] { "retreatsManualPerGame", "retreats started per game by RetreatCommand" },
        new[] { "retreatsDonePerGame", "retreats finished (arrived) per game" }, new[] { "retreatsAbortedPerGame", "retreats given up per game (no way left)" },
        new[] { "retreatDaysPerGame", "division-days spent retreating per game" },
        new[] { "closedLongPerGame", "division-days in a closed big-city region for more than retreatSiegeDays" }, new[] { "closedLongRetreatingPerGame", "  of them retreating" }, new[] { "closedLongExemptPerGame", "  of them exempt (part of the siege / attack order, or at home)" },
        new[] { "retreatWantedDaysPerGame", "division-days meeting a retreat condition without a retreat running" }, new[] { "retreatNoWayDaysPerGame", "  of them with no way home within retreatMaxSteps" },
    };

    static string F(string key, double v)
    {
        if (key == "games" || key == "gameDays" || key.EndsWith("MaxLife") || key.EndsWith("MaxStreak") || key == "frontMaxPieces") return v.ToString("0");
        if (key.EndsWith("Share") || key.EndsWith("ShareOfWarUnitDays")) return (v * 100).ToString("0.0") + "%";
        if (key.EndsWith("PerGame") && v >= 100) return v.ToString("0");
        return v.ToString("0.00");
    }

    static string Render(List<M> runs, Dictionary<string, Dictionary<string, double>> summary, Dictionary<string, Dictionary<string, double>> baseline,
        int seeds, int years, int humanDays, int humanSeeds, ulong baseSeed)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Front quality report");
        sb.AppendLine();
        sb.AppendLine("Generated by `Tools/headless/FrontQualityReport.cs` (`bash Tools/headless/run_tests.sh frontquality`). Scenario `zemlya`, base seed " + baseSeed + ", seed i = base + i x 7919. "
            + "All-AI: " + seeds + " seeds x " + years + " years. Human war scenarios: " + humanSeeds + " seeds x " + HumanTags.Length + " countries (" + string.Join(", ", HumanTags) + ") x " + Variants.Length + " variants x " + humanDays + " days.");
        sb.AppendLine();
        sb.AppendLine("## What is measured (everything is sampled once per game day, with the tool's own flood fills, so numbers are comparable across rule changes)");
        sb.AppendLine();
        sb.AppendLine("- **Pocket**: a connected same-controller component of at most " + PocketMaxTiles + " tiles whose every land neighbour outside it has the same other controller, and the two countries are at war. Peacetime exclaves are not counted. Identity across days = shared tile with the same controller; lifetime = days since first seen. 'Appearing' counts a pocket the first day it is seen.");
        sb.AppendLine("- **Isolated division** (countries at war only): its tile cannot be reached from the owner's supply sources (capital city tile; finished supply points on tiles it controls) through tiles controlled by the owner or an ally. Split in three: *own tile cut off* (a real pocket or cut-off corridor), *enemy ground* (the division stands on a tile held by an enemy outside any big-city region: a column that outran its supply) and *big-city region* (the city hex or a tile of a big-city region shielded by the city holder: sieges, which the big-city rule allows and this change leaves alone).");
        sb.AppendLine("- **Front pieces**: connected components of the own border tiles of a front (`Cache.Segments`); 1 = one contiguous line. A coast, a sea or a third country can legitimately split a front; the metric is for comparison before/after.");
        sb.AppendLine("- **Human war scenarios**: the human (IsAI = false) declares war on its weakest neighbour (army power) before day 1 with the starting divisions. `idle` = nothing else. `autoplan` = `FrontSystem.AutoPlan` every 2 days (as the AI does). `march` (an addition: it reproduces the reported symptom) = every 10 days all idle divisions get a move order to the enemy capital city tile; rejected orders are counted.");
        sb.AppendLine();

        string[] groups = { "all-AI", "human-idle", "human-autoplan", "human-march" };
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.Append("| metric |"); foreach (var gname in groups) if (summary.ContainsKey(gname)) sb.Append(" " + gname + " |"); sb.AppendLine();
        sb.Append("|---|"); foreach (var gname in groups) if (summary.ContainsKey(gname)) sb.Append("---|"); sb.AppendLine();
        foreach (var row in SummaryRows)
        {
            sb.Append("| " + row[1] + " |");
            foreach (var gname in groups) if (summary.ContainsKey(gname)) sb.Append(" " + F(row[0], summary[gname][row[0]]) + " |");
            sb.AppendLine();
        }
        sb.AppendLine();

        if (baseline != null)
        {
            sb.AppendLine("## Before / after (baseline = `Tools/headless/frontquality_baseline.json`)");
            sb.AppendLine();
            sb.AppendLine("| group | metric | before | after | change |");
            sb.AppendLine("|---|---|---|---|---|");
            string[] keys = { "pocketAppearPerMonth", "pocketsPerDay", "pocketMaxLife", "isoOwnDaysPerGame", "isoOwnBigDaysPerGame", "isoForeignDaysPerGame", "isoSiegeDaysPerGame", "isoForeignAllPerGame", "isoDivisionsPerGame", "isoMaxStreak", "frontPiecesMean", "tileChangesPerGame", "unitsLostPerGame" };
            foreach (var gname in groups)
            {
                if (!summary.ContainsKey(gname) || !baseline.ContainsKey(gname)) continue;
                foreach (string k in keys)
                {
                    double b, a = summary[gname][k];
                    if (!baseline[gname].TryGetValue(k, out b)) continue;
                    string ch = b == 0 ? (a == 0 ? "0" : "new") : ((a - b) / b * 100).ToString("+0;-0;0") + " %";
                    var label = SummaryRows.First(r => r[0] == k)[1];
                    sb.AppendLine("| " + gname + " | " + label + " | " + F(k, b) + " | " + F(k, a) + " | " + ch + " |");
                }
            }
            sb.AppendLine();
        }

        foreach (var gname in groups)
        {
            var l = runs.Where(r => r.Group == gname).ToList();
            if (l.Count == 0) continue;
            sb.AppendLine("## " + gname + ": per game");
            sb.AppendLine();
            sb.AppendLine("| game | pockets appeared (1-tile) | pocket-days | longest pocket (d) | isolated div-days (own cut off / enemy ground / big-city region) | isolated divisions | longest isolation (d) | front pieces mean / max | tile changes | divisions lost | rejected orders | note |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (var r in l)
                sb.AppendLine("| " + r.Label + " | " + r.PocketAppear + " (" + r.Pocket1Appear + ") | " + r.PocketDays + " | " + r.PocketMaxLife + " | " + r.IsoOwnDays + " / " + r.IsoForeignDays + " / " + r.IsoSiegeDays + " | " + r.IsoDivisions + " | " + r.IsoMaxStreak
                    + " | " + (r.FrontDays == 0 ? "-" : ((double)r.FrontPieces / r.FrontDays).ToString("0.00")) + " / " + r.FrontMaxPieces + " | " + r.TileChanges + " | " + r.UnitsLost + " | " + r.Rejected + " | " + r.Note + " |");
            sb.AppendLine();
            var longIso = l.Where(r => r.IsoMaxStreak >= 60).OrderByDescending(r => r.IsoMaxStreak).Take(6).ToList();
            if (longIso.Count > 0)
            {
                sb.AppendLine("Longest isolations (60 days or more) in this group, what the division was standing on at its record day:");
                sb.AppendLine();
                foreach (var r in longIso) sb.AppendLine("- " + r.Label + ": " + r.IsoMaxStreak + " days, " + r.IsoWho);
                sb.AppendLine();
            }
            var longPockets = l.Where(r => r.PocketMaxLife >= 60).OrderByDescending(r => r.PocketMaxLife).Take(5).ToList();
            if (longPockets.Count > 0)
            {
                sb.AppendLine("Longest pockets (60 days or more), what they were at their record day:");
                sb.AppendLine();
                foreach (var r in longPockets) sb.AppendLine("- " + r.Label + ": " + r.PocketMaxLife + " days, " + r.PocketWho);
                sb.AppendLine();
            }
            var others = l.Where(r => r.LongOtherWho.Count > 0).Take(6).ToList();
            if (others.Count > 0)
            {
                sb.AppendLine("Pockets that outlived 14 days although the enclave rule should have taken them (first cases):");
                sb.AppendLine();
                foreach (var r in others) foreach (var w in r.LongOtherWho.Take(2)) sb.AppendLine("- " + r.Label + ": " + w);
                sb.AppendLine();
            }
        }

        string notes = Path.Combine("Tools", "headless", "frontquality_notes.md");
        if (File.Exists(notes)) { sb.AppendLine("---"); sb.AppendLine(); sb.AppendLine(File.ReadAllText(notes)); }
        return sb.ToString();
    }
}
