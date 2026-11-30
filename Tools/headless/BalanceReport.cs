using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using GS.Core;

// Balance / AI sanity report. Runs the Zemlya scenario headless for N seeds x Y game years with every country on AI,
// then a "passive human" probe (each country in turn is a player who never issues a command), and writes
// Tools/headless/out/balance_report.md. Usage:  dotnet run -c Release --project Tools/headless/BalanceReport.csproj -- [seeds=5] [years=5] [probeDays=365]
// Or:  bash Tools/headless/run_tests.sh balance [seeds] [years]
// If Tools/headless/balance_notes.md exists it is appended verbatim (hand-written analysis; the tool never overwrites it).
public static class BalanceReport
{
    // ---- pathology thresholds (stated BEFORE any fix; the report flags against these) ----
    const int ThrEnemiesVsPlayer = 3;     // > 3 distinct enemy countries at war with a (passive) player within the first 90 days
    const int ThrPlayerWindowDays = 90;
    const int ThrZeroIncomeDays = 60;     // alive country with money income <= 0 for more than 60 days in a row
    const int ThrStuckDays = 30;          // division with a move order that did not change tile for more than 30 days (not in battle)
    const int ThrNoSupplyDays = 30;       // AI at war for 30+ days, money >= 2 x point cost, owns no supply point, for more than 30 such days
    const int ThrEliminatedDays = 365;    // any country eliminated within the first year
    const int ThrPeaceLosses = 3;         // P6 (added after the first run): more than 3 divisions destroyed while the country was at peace, per 5-year game
    const int ThrSuicideDays = 180;       // P7: an AI-declared war ...
    const int ThrSuicideLossPercent = 25; // ... in which the declarer loses more than 25 % of its divisions within 180 days ...
                                          // ... without ever holding a region-worth (average tiles per region) of enemy-owned tiles

    sealed class Agg
    {
        public string Tag;
        public long StuckUnitDays; public int Lost, LostInPeace, Disbanded, SpBuilt, WarsAttacked, WarsDefended;
        public int ZeroIncomeStreak, ZeroIncomeMax, StuckUnits, StuckMax, NoSupplyDays, NoSupplyStreakMax;
        public int AtWarStreak;
        public int FirstDefeatDay = -1;
        public List<long> YearMoney = new List<long>(), YearManpower = new List<long>();
        public int MaxEnemiesFirst90;
    }

    sealed class WarTrack
    {
        public int Id, Declarer, Target, StartDay, EndDay = -1, D0, Lost;
        public string Reason;
        public int PeakOcc, LastOccAtt, LastOccDef;        // tiles of the other side (by owner) held by the attackers / by the defenders
        public bool TargetDefeated, DeclarerDefeated, Finalized, Suicidal;
        public string Outcome = "ongoing";
        public int LostWindow;                              // divisions lost by the declarer inside the 180-day window
        public int DeclarerUncovered = -1, TargetUncovered = -1;   // other (non-allied, not the enemy) borders without a single own division near them at the declaration
        public int RepeatOfPair;                            // days since the previous war of the same declarer -> target pair started in this game (0 = first)
    }

    sealed class SeedResult
    {
        public List<WarTrack> Wars = new List<WarTrack>();
        public Dictionary<string, int> Rejects = new Dictionary<string, int>();
        public int RegionWorth;
        public int Seed; public ulong ScenarioSeed;
        public Agg[] A;
        public int FirstWarDay = -1; public string FirstWar = "none";
        public List<int> WarsPerYear = new List<int>(), TilesPerYear = new List<int>(), RegionsPerYear = new List<int>();
        public List<long> MsPerYear = new List<long>();
        public List<string> Declarations = new List<string>();
        public List<string> Defeated = new List<string>();
        public double SupplyOutShare, SupplyOutShareAtWar; public long UnitDaysAll, UnitDaysOut, UnitDaysWar, UnitDaysWarOut;
        public int Cascades, Declared, Joined; public double AvgSidesAttackers;
        public List<string> Flags = new List<string>();
        public int PlayerLikeEnemiesMax;
        public int PlansStarted, PlanDays, PlanWarsFromPlan; public long StuckPeaceDays;
        public int Deals, WhitePeaces, Capitulations;                 // how wars ended (PeaceMade "deal" / "white_peace", CountryDefeated)
        public List<string> RegionMoves = new List<string>();         // "d123 TNR -> VAL tnr_05 (deal|capitulation)"
        public List<string> DealLines = new List<string>();           // the debug line of every deal: war id, scores
        public Dictionary<string, int> GainsPerCountryYear = new Dictionary<string, int>();   // "TAG:year" -> regions gained   // concentration plan: plans started, country-days with a plan, wars declared by a country that had a plan the day before
    }

    sealed class ProbeResult { public string Tag; public int Day1War = -1; public string Attacker = "-"; public int MaxEnemies90, MaxEnemies365, WarsAgainst365; public int DefeatedDay = -1; public string FirstReason = "-"; }

    public static int Main(string[] args)
    {
        int seeds = args.Length > 0 ? int.Parse(args[0]) : 5;
        int years = args.Length > 1 ? int.Parse(args[1]) : 5;
        int probeDays = args.Length > 2 ? int.Parse(args[2]) : 365;
        string data = Environment.GetEnvironmentVariable("GS_DATA") ?? "Assets/StreamingAssets/Data";
        string outDir = Path.Combine("Tools", "headless", "out");
        Directory.CreateDirectory(outDir);

        var db = DataLoader.LoadDatabase(data);
        MapData map; var sc = DataLoader.LoadScenario(data, "zemlya", out map);
        ulong baseSeed = sc.Seed;

        var results = new List<SeedResult>();
        for (int i = 0; i < seeds; i++)
        {
            sc.Seed = baseSeed + (ulong)i * 7919UL;
            Console.WriteLine("[balance] seed " + i + " (" + sc.Seed + ") " + years + " years ...");
            results.Add(RunSeed(db, sc, map, i, years));
        }

        var probes = new List<List<ProbeResult>>();
        for (int i = 0; i < seeds; i++)
        {
            sc.Seed = baseSeed + (ulong)i * 7919UL;
            Console.WriteLine("[balance] passive-player probe, seed " + i + " ...");
            probes.Add(Probe(db, sc, map, probeDays));
        }
        sc.Seed = baseSeed;

        string path = Path.Combine(outDir, "balance_report.md");
        File.WriteAllText(path, Render(db, sc, results, probes, years, probeDays, baseSeed), new UTF8Encoding(false));
        Console.WriteLine("[balance] wrote " + path);
        int flags = results.Sum(r => r.Flags.Count);
        Console.WriteLine("[balance] pathology flags in the all-AI runs: " + flags);
        return 0;
    }

    // ------------------------------------------------------------------------------------------------ one all-AI game
    static SeedResult RunSeed(Database db, ScenarioDef sc, MapData map, int seedIndex, int years)
    {
        var st = ScenarioBuilder.Build(db, sc, map);
        var sim = ScenarioBuilder.StartGame(db, st, sc);
        var r = new SeedResult { Seed = seedIndex, ScenarioSeed = sc.Seed, A = new Agg[st.Countries.Count] };
        for (int i = 0; i < r.A.Length; i++) r.A[i] = new Agg { Tag = st.Countries[i].Tag };
        long spCost = SupplyPointSystem.CostMoney(sim) * 2;
        var uncoveredSince = new Dictionary<int, int>[st.Countries.Count]; for (int i = 0; i < uncoveredSince.Length; i++) uncoveredSince[i] = new Dictionary<int, int>();
        var unitTile = new Dictionary<int, int>(); var unitSince = new Dictionary<int, int>(); var unitStuck = new HashSet<int>();
        int warsY = 0, tilesY = 0, regionsY = 0; var sw = Stopwatch.StartNew();
        int sidesSum = 0;
        var prevOwner = new int[st.Regions.Count]; for (int i = 0; i < prevOwner.Length; i++) prevOwner[i] = st.Regions[i].Owner;
        var planBefore = new int[st.Countries.Count]; for (int i = 0; i < planBefore.Length; i++) planBefore[i] = -1;
        int days = years * 365;
        int regionWorth = Math.Max(1, st.Tiles.Length / Math.Max(1, st.Regions.Count));   // average tiles per region = "a region-worth"
        r.RegionWorth = regionWorth;
        for (int d = 0; d < days; d++)
        {
            for (int i = 0; i < planBefore.Length; i++) planBefore[i] = st.Countries[i].WarPlanTarget;   // the plan a country had before today's tick
            sim.Tick();
            for (int i = 0; i < planBefore.Length; i++)
            {
                int pn = st.Countries[i].WarPlanTarget;
                if (pn >= 0) { r.PlanDays++; if (pn != planBefore[i]) r.PlansStarted++; }
            }
            var disbandedNow = new HashSet<int>();
            foreach (var ev in sim.Events) if (ev.Type == SimEventType.CountryDefeated) disbandedNow.Add(ev.Country);
            foreach (var ev in sim.Events)
            {
                switch (ev.Type)
                {
                    case SimEventType.WarDeclared:
                        if (ev.Text != null && ev.Text.StartsWith("joined")) { r.Joined++; break; }   // an ally pulled in, not a new war
                        warsY++; r.Declared++;
                        r.A[ev.Country].WarsAttacked++; r.A[ev.Other].WarsDefended++;
                        if (r.FirstWarDay < 0) { r.FirstWarDay = d + 1; r.FirstWar = st.Countries[ev.Country].Tag + " -> " + st.Countries[ev.Other].Tag; }
                        var war = st.Wars.LastOrDefault(w => w.Attackers.Contains(ev.Country) && w.Defenders.Contains(ev.Other));
                        if (war != null)
                        {
                            var line = sim.DebugLog.LastOrDefault(l => l.Contains("war#" + war.Id + " "));
                            int k = line == null ? -1 : line.IndexOf("reason=");
                            var track = new WarTrack { Id = war.Id, Declarer = ev.Country, Target = ev.Other, StartDay = d + 1, D0 = st.Units.Count(x => x.Owner == ev.Country), Reason = k >= 0 ? line.Substring(k + 7) : "-" };
                            track.DeclarerUncovered = UncoveredOthers(sim, ev.Country, ev.Other); track.TargetUncovered = UncoveredOthers(sim, ev.Other, ev.Country);
                            foreach (var prevWar in r.Wars) if (prevWar.Declarer == ev.Country && prevWar.Target == ev.Other) track.RepeatOfPair = d + 1 - prevWar.StartDay;
                            r.Wars.Add(track);
                            if (planBefore[ev.Country] == ev.Other) r.PlanWarsFromPlan++;
                        }
                        if (war != null) { sidesSum += war.Attackers.Count; if (war.Attackers.Count + war.Defenders.Count > 2) r.Cascades++; }
                        break;
                    case SimEventType.TileControllerChanged: tilesY++; break;
                    case SimEventType.RegionOwnerChanged:
                        regionsY++;
                        {
                            int from = prevOwner[ev.Other], to = ev.Country;
                            bool byDeal = sim.Events.Any(x => x.Type == SimEventType.PeaceMade && x.Text == "deal");
                            r.RegionMoves.Add("d" + (d + 1) + " " + (from >= 0 ? st.Countries[from].Tag : "-") + " -> " + (to >= 0 ? st.Countries[to].Tag : "-") + " " + ev.Text + (byDeal ? " (deal)" : " (capitulation)"));
                            if (to >= 0) { string gk = st.Countries[to].Tag + ":" + (d / 365 + 1); int gv; r.GainsPerCountryYear.TryGetValue(gk, out gv); r.GainsPerCountryYear[gk] = gv + 1; }
                        }
                        break;
                    case SimEventType.PeaceMade:
                        if (ev.Text == "deal") { r.Deals++; var dl = sim.DebugLog.LastOrDefault(l => l.Contains(" ends (deal)")); if (dl != null) r.DealLines.Add(dl); }
                        else if (ev.Text == "white_peace") r.WhitePeaces++;
                        break;
                    case SimEventType.UnitDestroyed:
                        if (disbandedNow.Contains(ev.Country)) r.A[ev.Country].Disbanded++;
                        else
                        {
                            r.A[ev.Country].Lost++; if (!sim.IsAtAnyWar(ev.Country)) r.A[ev.Country].LostInPeace++;
                            foreach (var wt in r.Wars) if (!wt.Finalized && wt.Declarer == ev.Country) wt.Lost++;   // P7: only losses inside the window count (a track is finalized after 180 days or at the end of its war)
                        }
                        break;
                    case SimEventType.SupplyPointBuilt: r.A[ev.Country].SpBuilt++; break;
                    case SimEventType.CountryDefeated:
                        r.Capitulations++;
                        r.A[ev.Country].FirstDefeatDay = d + 1;
                        foreach (var wt in r.Wars) if (wt.EndDay < 0) { if (wt.Target == ev.Country) wt.TargetDefeated = true; if (wt.Declarer == ev.Country) wt.DeclarerDefeated = true; }
                        r.Defeated.Add(st.Date + " (day " + (d + 1) + ") " + st.Countries[ev.Country].Tag);
                        break;
                }
            }

            for (int i = 0; i < prevOwner.Length; i++) prevOwner[i] = st.Regions[i].Owner;
            TrackWars(st, r, d, regionWorth);
#if HAS_WAR_EVAL
            if (d % 30 == 15) TallyEvaluations(sim, r);
#endif

            // daily samplers
            foreach (var c in st.Countries)
            {
                var a = r.A[c.Index];
                if (!c.Alive) { a.ZeroIncomeStreak = 0; a.AtWarStreak = 0; continue; }
                if (c.MoneyRate <= 0) { if (++a.ZeroIncomeStreak > a.ZeroIncomeMax) a.ZeroIncomeMax = a.ZeroIncomeStreak; } else a.ZeroIncomeStreak = 0;
                bool war = sim.IsAtAnyWar(c.Index);
                a.AtWarStreak = war ? a.AtWarStreak + 1 : 0;
                // P4, sampled weekly: a specific own war-border region (next to an enemy-held tile) of an AI that has money for 2 points,
                // without a supply point although the limits allow one; the longest time any region stayed in that state
                if (c.IsAI && d % 7 == 0)
                {
                    var now = new HashSet<int>();
                    if (war && c.Money >= spCost) foreach (int ri in UncoveredWarBorder(sim, c)) now.Add(ri);
                    var dict = uncoveredSince[c.Index];
                    foreach (int ri in dict.Keys.ToList()) if (!now.Contains(ri)) dict.Remove(ri);
                    foreach (int ri in now)
                    {
                        int since; if (!dict.TryGetValue(ri, out since)) { since = d; dict[ri] = d; }
                        if (d - since > a.NoSupplyStreakMax) a.NoSupplyStreakMax = d - since;
                    }
                }
                if (d < ThrPlayerWindowDays) { int e = EnemyCount(sim, c.Index); if (e > a.MaxEnemiesFirst90) a.MaxEnemiesFirst90 = e; }
            }
            foreach (var u in st.Units)
            {
                r.UnitDaysAll++; bool atWar = sim.IsAtAnyWar(u.Owner);
                if (!u.Supplied) r.UnitDaysOut++;
                if (atWar) { r.UnitDaysWar++; if (!u.Supplied) r.UnitDaysWarOut++; }
                int prev;
                if (!unitTile.TryGetValue(u.Id, out prev) || prev != u.Tile || u.Path.Count == 0 || u.BattleId != 0) { unitTile[u.Id] = u.Tile; unitSince[u.Id] = d; }
                else
                {
                    int stuck = d - unitSince[u.Id];
                    var a = r.A[u.Owner];
                    if (stuck > a.StuckMax) a.StuckMax = stuck;
                    if (stuck > ThrStuckDays) { if (!atWar) r.StuckPeaceDays++; a.StuckUnitDays++; if (unitStuck.Add(u.Id)) a.StuckUnits++; }
                }
            }

            if (d % 365 == 364)
            {
                r.WarsPerYear.Add(warsY); r.TilesPerYear.Add(tilesY); r.RegionsPerYear.Add(regionsY); r.MsPerYear.Add(sw.ElapsedMilliseconds);
                warsY = tilesY = regionsY = 0; sw.Restart();
                foreach (var c in st.Countries) { r.A[c.Index].YearMoney.Add(c.Alive ? c.Money : 0); r.A[c.Index].YearManpower.Add(c.Alive ? c.Manpower : 0); }
            }
        }
        r.SupplyOutShare = r.UnitDaysAll == 0 ? 0 : (double)r.UnitDaysOut / r.UnitDaysAll;
        r.SupplyOutShareAtWar = r.UnitDaysWar == 0 ? 0 : (double)r.UnitDaysWarOut / r.UnitDaysWar;
        r.AvgSidesAttackers = r.Declared == 0 ? 0 : (double)sidesSum / r.Declared;
        foreach (var line in sim.DebugLog.Take(14)) r.Declarations.Add(line);

        // flags against the thresholds
        foreach (var a in r.A)
        {
            if (a.MaxEnemiesFirst90 > ThrEnemiesVsPlayer) r.Flags.Add(a.Tag + ": " + a.MaxEnemiesFirst90 + " enemy countries at once in the first " + ThrPlayerWindowDays + " days (threshold " + ThrEnemiesVsPlayer + ")");
            if (a.ZeroIncomeMax > ThrZeroIncomeDays) r.Flags.Add(a.Tag + ": income <= 0 for " + a.ZeroIncomeMax + " days in a row (threshold " + ThrZeroIncomeDays + ")");
            if (a.StuckUnits > 0) r.Flags.Add(a.Tag + ": " + a.StuckUnits + " division(s) stuck > " + ThrStuckDays + " days with a move order (longest " + a.StuckMax + ")");
            if (a.NoSupplyStreakMax > ThrNoSupplyDays) r.Flags.Add(a.Tag + ": at war, money available, one war-border region without a supply point for " + a.NoSupplyStreakMax + " days (threshold " + ThrNoSupplyDays + ")");
            if (a.LostInPeace > ThrPeaceLosses) r.Flags.Add(a.Tag + ": " + a.LostInPeace + " divisions destroyed while at peace (threshold " + ThrPeaceLosses + ")");
            if (a.FirstDefeatDay > 0 && a.FirstDefeatDay <= ThrEliminatedDays) r.Flags.Add(a.Tag + ": eliminated on day " + a.FirstDefeatDay + " (first year)");
        }
        foreach (var wt in r.Wars)
            if (wt.Suicidal) r.Flags.Add("P7 suicidal war #" + wt.Id + " " + st.Countries[wt.Declarer].Tag + " -> " + st.Countries[wt.Target].Tag + " (day " + wt.StartDay + "): lost " + wt.Lost + " of " + wt.D0 + " divisions, peak " + wt.PeakOcc + " tiles held (a region-worth is " + regionWorth + ")");
        return r;
    }

    // ---- wars: outcomes and the "suicidal war" pathology (P7). Works on events + tile data only, so it also runs on the code before the war evaluation.
    static void TrackWars(GameState st, SeedResult r, int d, int regionWorth)
    {
        foreach (var wt in r.Wars)
        {
            if (wt.EndDay >= 0) continue;
            var w = st.Wars.FirstOrDefault(x => x.Id == wt.Id);
            int age = d + 1 - wt.StartDay;
            if (w != null)
            {
                int occA = 0, occD = 0;
                var att = new bool[st.Countries.Count]; var def = new bool[st.Countries.Count];
                foreach (int x in w.Attackers) att[x] = true;
                foreach (int x in w.Defenders) def[x] = true;
                for (int t = 0; t < st.Tiles.Length; t++)
                {
                    int o = st.Tiles[t].Owner, c = st.Tiles[t].Controller;
                    if (o < 0 || c < 0 || o == c) continue;
                    if (def[o] && att[c]) occA++; else if (att[o] && def[c]) occD++;
                }
                wt.LastOccAtt = occA; wt.LastOccDef = occD;
                if (occA > wt.PeakOcc) wt.PeakOcc = occA;
            }
            else
            {
                wt.EndDay = d + 1;   // the war ended during this tick; the occupation sampled yesterday is the state before the peace reset the tiles
                int diff = wt.LastOccAtt - wt.LastOccDef;
                wt.Outcome = wt.TargetDefeated ? "attacker" : wt.DeclarerDefeated ? "defender" : diff >= regionWorth ? "attacker" : diff <= -regionWorth ? "defender" : "stalemate";
            }
            if (!wt.Finalized && (w == null || age >= ThrSuicideDays))
            {
                wt.Finalized = true;
                wt.LostWindow = wt.Lost;
                wt.Suicidal = wt.D0 > 0 && wt.Lost * 100 > wt.D0 * ThrSuicideLossPercent && wt.PeakOcc < regionWorth;
            }
        }
    }

#if HAS_WAR_EVAL
    // why the AI did not start a war: the first failed condition of every (AI country at peace, neighbour) pair, sampled every 30 days
    static void TallyEvaluations(Simulation sim, SeedResult r)
    {
        var s = sim.State; var adj = WarEvaluation.OwnerAdjacency(sim);
        foreach (var c in s.Countries)
        {
            if (!c.IsAI || !c.Alive || c.Minor) continue;
            var cx = new WarEvaluation.Context(sim, c.Index, adj);
            for (int n = 0; n < s.Countries.Count; n++)
            {
                if (n == c.Index || !s.Countries[n].Alive || cx.BorderTiles[n] == null || sim.Allied(c.Index, n)) continue;
                var ev = WarEvaluation.Evaluate(cx, n);
                string key = ev.Ok ? "ok" : ev.Fail; int k = key.IndexOf(':'); if (k > 0 && !key.StartsWith("not_declarable")) key = key.Substring(0, k);   // not_declarable keeps its reason (treaty, political power, ...)
                int cnt; r.Rejects.TryGetValue(key, out cnt); r.Rejects[key] = cnt + 1;
            }
        }
    }
#endif

    /// <summary>Other borders of `a` (alive neighbours that are neither allied with it nor `enemy`) with no own division within AiWarBorderRadius of them.</summary>
    static int UncoveredOthers(Simulation sim, int a, int enemy)
    {
        var s = sim.State; int n = s.Countries.Count;
        var cx = new WarEvaluation.Context(sim, a, WarEvaluation.OwnerAdjacency(sim));
        int uncovered = 0;
        for (int o = 0; o < n; o++)
        {
            if (o == a || o == enemy || cx.BorderTiles[o] == null || !s.Countries[o].Alive || sim.Allied(a, o)) continue;
            var near = cx.Near(o); bool any = false;
            foreach (var u in s.Units) if (u.Owner == a && near[u.Tile]) { any = true; break; }
            if (!any) uncovered++;
        }
        return uncovered;
    }

    static List<int> UncoveredWarBorder(Simulation sim, CountryState c)
    {
        var s = sim.State;
        var list = new List<int>();
        if (SupplyPointSystem.CountOf(sim, c.Index) >= sim.Db.Rules.SupplyPointMaxPerCountry) return list;
        for (int ri = 0; ri < s.Regions.Count; ri++)
        {
            var r = s.Regions[ri];
            if (r.Owner != c.Index || r.Controller != c.Index || r.CityTile < 0) continue;
            if (sim.Cache.SupplyPointAt(r.CityTile) != null || SupplyPointSystem.CountInRegion(sim, ri) >= sim.Db.Rules.SupplyPointMaxPerRegion) continue;
            if (AISystem.IsWarBorderRegion(sim, c.Index, r)) list.Add(ri);
        }
        return list;
    }

    static int EnemyCount(Simulation sim, int country)
    {
        var set = new HashSet<int>();
        foreach (var w in sim.State.Wars)
        {
            if (w.Attackers.Contains(country)) foreach (int e in w.Defenders) set.Add(e);
            else if (w.Defenders.Contains(country)) foreach (int e in w.Attackers) set.Add(e);
        }
        return set.Count;
    }

    // ------------------------------------------------------------------------------------------------ passive human probe
    static List<ProbeResult> Probe(Database db, ScenarioDef sc, MapData map, int days)
    {
        var list = new List<ProbeResult>();
        int n = ScenarioBuilder.Build(db, sc, map).Countries.Count;
        for (int ci = 0; ci < n; ci++)
        {
            var st = ScenarioBuilder.Build(db, sc, map);
            var sim = ScenarioBuilder.StartGame(db, st, sc);
            st.PlayerCountry = ci; st.Countries[ci].IsAI = false;     // a human who does nothing at all (speed-5 AFK is the worst case)
            var p = new ProbeResult { Tag = st.Countries[ci].Tag };
            var seenWars = new HashSet<int>();
            for (int d = 0; d < days; d++)
            {
                sim.Tick();
                int e = EnemyCount(sim, ci);
                if (d < ThrPlayerWindowDays && e > p.MaxEnemies90) p.MaxEnemies90 = e;
                if (e > p.MaxEnemies365) p.MaxEnemies365 = e;
                foreach (var w in st.Wars) if ((w.Defenders.Contains(ci) || w.Attackers.Contains(ci)) && seenWars.Add(w.Id)) p.WarsAgainst365++;
                if (p.Day1War < 0 && e > 0)
                {
                    p.Day1War = d + 1;
                    var w0 = st.Wars.FirstOrDefault(w => w.Attackers.Contains(ci) || w.Defenders.Contains(ci));
                    if (w0 != null) p.Attacker = string.Join(",", (w0.Defenders.Contains(ci) ? w0.Attackers : w0.Defenders).Select(x => st.Countries[x].Tag));
                    var line = sim.DebugLog.LastOrDefault(l => l.Contains("-> " + p.Tag + " "));
                    if (line != null) { int k = line.IndexOf("reason="); p.FirstReason = k >= 0 ? line.Substring(k + 7) : line; }
                }
                if (!st.Countries[ci].Alive && p.DefeatedDay < 0) { p.DefeatedDay = d + 1; break; }
            }
            list.Add(p);
        }
        return list;
    }

    // ------------------------------------------------------------------------------------------------ rendering
    static void RenderWars(StringBuilder sb, List<SeedResult> results, int years)
    {
        sb.AppendLine("## Wars: outcomes, winners, suicidal wars (P7)");
        sb.AppendLine();
        sb.AppendLine("Outcome of a war (declarer = attacker): `attacker` if the target was eliminated or, just before the end, the attackers held at least a region-worth more enemy-owned tiles than the defenders; `defender` the same the other way round; `stalemate` otherwise (white peace after a stand-off); `ongoing` = still running when the game ended. Occupation is sampled every day; the peace resets the tiles, so the last sample before the end is used.");
        sb.AppendLine();
        sb.AppendLine("| seed | wars | per year | attacker won | defender won | stalemate | ongoing | median length (days) | futile | costly | suicidal (P7) |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        int tw = 0, ta = 0, td = 0, ts = 0, to = 0, tsu = 0, tfu = 0, tco = 0; var lengths = new List<long>();
        foreach (var r in results)
        {
            var w = r.Wars; var ended = w.Where(x => x.EndDay >= 0).ToList();
            var len = ended.Select(x => (long)(x.EndDay - x.StartDay)).ToList(); lengths.AddRange(len);
            int a = w.Count(x => x.Outcome == "attacker"), dd = w.Count(x => x.Outcome == "defender"), s = w.Count(x => x.Outcome == "stalemate"), o = w.Count(x => x.EndDay < 0), su = w.Count(x => x.Suicidal);
            int fu = w.Count(x => x.Finalized && x.PeakOcc < r.RegionWorth), co = w.Count(x => x.Finalized && x.D0 > 0 && x.Lost * 100 > x.D0 * ThrSuicideLossPercent);
            tw += w.Count; ta += a; td += dd; ts += s; to += o; tsu += su; tfu += fu; tco += co;
            sb.AppendLine("| " + r.Seed + " | " + w.Count + " | " + string.Join(" / ", r.WarsPerYear) + " | " + a + " | " + dd + " | " + s + " | " + o + " | " + (len.Count == 0 ? "-" : Median(len).ToString()) + " | " + fu + " | " + co + " | " + su + " |");
        }
        sb.AppendLine("| **all** | **" + tw + "** | " + (results.Count == 0 ? "-" : ((double)tw / (results.Count * years)).ToString("0.00")) + " | " + ta + " | " + td + " | " + ts + " | " + to + " | " + (lengths.Count == 0 ? "-" : Median(lengths).ToString()) + " | " + tfu + " | " + tco + " | **" + tsu + "** |");
        sb.AppendLine();
        sb.AppendLine("Futile = the attackers never held a region-worth (average tiles per region) of enemy-owned tiles; costly = the declarer lost more than " + ThrSuicideLossPercent + " % of its divisions inside the " + ThrSuicideDays + "-day window (both only for wars whose window is complete). Suicidal (P7) = futile AND costly.");
        sb.AppendLine();

        sb.AppendLine("Who won: per country as declarer (attacker won / stalemate / defender won) and as target (defended successfully = `defender` outcome / stalemate / lost = `attacker` outcome), all seeds together.");
        sb.AppendLine();
        sb.AppendLine("| country | declared: won / stalemate / lost | targeted: held / stalemate / lost |");
        sb.AppendLine("|---|---|---|");
        var tags = results[0].A.Select(x => x.Tag).ToList();
        for (int i = 0; i < tags.Count; i++)
        {
            var asDecl = results.SelectMany(r => r.Wars).Where(x => x.Declarer == i && x.EndDay >= 0).ToList();
            var asTarget = results.SelectMany(r => r.Wars).Where(x => x.Target == i && x.EndDay >= 0).ToList();
            if (asDecl.Count + asTarget.Count == 0) continue;
            sb.AppendLine("| " + tags[i] + " | " + asDecl.Count(x => x.Outcome == "attacker") + " / " + asDecl.Count(x => x.Outcome == "stalemate") + " / " + asDecl.Count(x => x.Outcome == "defender")
                + " | " + asTarget.Count(x => x.Outcome == "defender") + " / " + asTarget.Count(x => x.Outcome == "stalemate") + " / " + asTarget.Count(x => x.Outcome == "attacker") + " |");
        }
        sb.AppendLine();
        sb.AppendLine("Only wars that ended inside the game are counted in the country table.");
        sb.AppendLine();

        sb.AppendLine("Every war (seed: day, declarer -> target, outcome, length, losses of the declarer inside the window / divisions at declaration, peak enemy-owned tiles held by the attackers):");
        sb.AppendLine();
        sb.AppendLine("```");
        foreach (var r in results)
            foreach (var x in r.Wars)
                sb.AppendLine("s" + r.Seed + " d" + x.StartDay + " " + r.A[x.Declarer].Tag + "->" + r.A[x.Target].Tag + " " + x.Outcome + (x.EndDay >= 0 ? " " + (x.EndDay - x.StartDay) + "d" : "") + " lost " + (x.Finalized ? x.LostWindow : x.Lost) + "/" + x.D0 + " peak " + x.PeakOcc + (x.Suicidal ? "  SUICIDAL" : ""));
        if (tw == 0) sb.AppendLine("(no wars)");
        sb.AppendLine("```");
        sb.AppendLine();

        var rej = new Dictionary<string, int>();
        foreach (var r in results) foreach (var kv in r.Rejects) { int c; rej.TryGetValue(kv.Key, out c); rej[kv.Key] = c + kv.Value; }
        if (rej.Count > 0)
        {
            sb.AppendLine("Why the AI did not declare (first failed condition of the war evaluation for every AI country at peace and every neighbour it is not allied with, sampled every 30 days, all seeds; `ok` = all conditions held at that moment):");
            sb.AppendLine();
            sb.AppendLine("| first failed condition | samples |");
            sb.AppendLine("|---|---|");
            foreach (var kv in rej.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal)) sb.AppendLine("| " + kv.Key + " | " + kv.Value + " |");
            sb.AppendLine();
        }
    }

    // ---- who starts wars, the concentration plan, uncovered borders, repeated wars
    static void RenderAttackers(StringBuilder sb, List<SeedResult> results, int years)
    {
        sb.AppendLine("## Attackers and the concentration plan");
        sb.AppendLine();
        sb.AppendLine("Uncovered = other borders (neighbours that are neither allied nor the enemy) with no own division within the border radius at the moment of the declaration; for the declarer the war evaluation makes this 0 by construction, so a non-zero value is a bug. Target uncovered is informational (how often the victim has an empty border). Repeat = a war of the same declarer -> target pair that started within 400 days after the previous one in the same game.");
        sb.AppendLine();
        sb.AppendLine("| seed | wars | wars per year | distinct attackers | plans started | plan country-days | wars from a plan | declarer with an uncovered border | target with an uncovered border | repeat wars (<= 400 d / all) | stuck division-days at peace (P3 part) |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        var all = new SortedSet<string>(StringComparer.Ordinal); int tw = 0, tp = 0, tpd = 0, tpw = 0, tdu = 0, ttu = 0, trs = 0, tra = 0;
        foreach (var r in results)
        {
            var att = new SortedSet<string>(r.Wars.Select(x => r.A[x.Declarer].Tag), StringComparer.Ordinal); foreach (var t in att) all.Add(t);
            int du = r.Wars.Count(x => x.DeclarerUncovered > 0), tu = r.Wars.Count(x => x.TargetUncovered > 0);
            int rs = r.Wars.Count(x => x.RepeatOfPair > 0 && x.RepeatOfPair <= 400), ra = r.Wars.Count(x => x.RepeatOfPair > 0);
            tw += r.Wars.Count; tp += r.PlansStarted; tpd += r.PlanDays; tpw += r.PlanWarsFromPlan; tdu += du; ttu += tu; trs += rs; tra += ra;
            sb.AppendLine("| " + r.Seed + " | " + r.Wars.Count + " | " + string.Join(" / ", r.WarsPerYear) + " | " + att.Count + " (" + string.Join(",", att) + ") | " + r.PlansStarted + " | " + r.PlanDays + " | " + r.PlanWarsFromPlan + " | " + du + " | " + tu + " | " + rs + " / " + ra + " | " + r.StuckPeaceDays + " |");
        }
        sb.AppendLine("| **all** | **" + tw + "** | " + (results.Count == 0 ? "-" : ((double)tw / (results.Count * years)).ToString("0.00")) + " | **" + all.Count + "** (" + string.Join(",", all) + ") | " + tp + " | " + tpd + " | " + tpw + " | " + tdu + " | " + ttu + " | " + trs + " / " + tra + " | " + results.Sum(x => x.StuckPeaceDays) + " |");
        sb.AppendLine();
    }

    // ---- conquests: how wars end, regions that changed owner, land rush
    static void RenderConquests(StringBuilder sb, List<SeedResult> results, int years)
    {
        sb.AppendLine("## Conquests: war score, peace deals, regions that changed owner");
        sb.AppendLine();
        sb.AppendLine("A region change = a `RegionOwnerChanged` event (peace deal or capitulation). Target for an all-AI world: 0.2 - 1 region changes per game year. 'Deal' = peace deal with regions, 'white' = bilateral white peace. 'Biggest gain' = most regions one country gained in one game year (land rush if high).");
        sb.AppendLine();
        sb.AppendLine("| seed | wars | deals | white peaces | capitulations | regions changed | per year | countries that gained | biggest gain (one country, one year) |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|");
        int tw = 0, td = 0, tp = 0, tc = 0, tr = 0; var gainers = new SortedSet<string>(StringComparer.Ordinal); int big = 0;
        foreach (var r in results)
        {
            var g = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var m in r.RegionMoves) { int k = m.IndexOf("-> "); g.Add(m.Substring(k + 3, 3)); }
            foreach (var t in g) gainers.Add(t);
            int bg = r.GainsPerCountryYear.Count == 0 ? 0 : r.GainsPerCountryYear.Values.Max(); if (bg > big) big = bg;
            tw += r.Wars.Count; td += r.Deals; tp += r.WhitePeaces; tc += r.Capitulations; tr += r.RegionMoves.Count;
            sb.AppendLine("| " + r.Seed + " | " + r.Wars.Count + " | " + r.Deals + " | " + r.WhitePeaces + " | " + r.Capitulations + " | " + r.RegionMoves.Count + " | " + ((double)r.RegionMoves.Count / years).ToString("0.00") + " | " + g.Count + " (" + string.Join(",", g) + ") | " + bg + " |");
        }
        sb.AppendLine("| **all** | " + tw + " | " + td + " | " + tp + " | " + tc + " | **" + tr + "** | **" + (results.Count == 0 ? "-" : ((double)tr / (results.Count * years)).ToString("0.00")) + "** | " + gainers.Count + " (" + string.Join(",", gainers) + ") | " + big + " |");
        sb.AppendLine();
        sb.AppendLine("Every region change (seed: day, old owner -> new owner, region, how):");
        sb.AppendLine();
        sb.AppendLine("```");
        foreach (var r in results) foreach (var m in r.RegionMoves) sb.AppendLine("s" + r.Seed + " " + m);
        if (tr == 0) sb.AppendLine("(none)");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("Every deal (war, final scores attacker:defender):");
        sb.AppendLine();
        sb.AppendLine("```");
        foreach (var r in results) foreach (var l in r.DealLines) sb.AppendLine("s" + r.Seed + " " + l);
        if (td == 0) sb.AppendLine("(none)");
        sb.AppendLine("```");
        sb.AppendLine();
    }

    static long Median(List<long> v) { if (v.Count == 0) return 0; var s = v.OrderBy(x => x).ToList(); return s[s.Count / 2]; }

    static string Render(Database db, ScenarioDef sc, List<SeedResult> results, List<List<ProbeResult>> probes, int years, int probeDays, ulong baseSeed)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Balance report");
        sb.AppendLine();
        sb.AppendLine("Generated by `Tools/headless/BalanceReport.cs` (`bash Tools/headless/run_tests.sh balance`). Scenario `zemlya`, " + results.Count + " seeds x " + years + " game years, all countries AI. Base seed " + baseSeed + ", seed i = base + i x 7919.");
        sb.AppendLine("Money in whole units, manpower in people. 'Lost' = divisions destroyed (combat or out-of-supply attrition); 'disbanded' = divisions removed because the country capitulated.");
        sb.AppendLine();
        sb.AppendLine("## Pathology thresholds (fixed before any fix)");
        sb.AppendLine();
        sb.AppendLine("| # | Pathology | Threshold |");
        sb.AppendLine("|---|---|---|");
        sb.AppendLine("| P1 | Too many simultaneous enemies for one country (also for a passive player) | more than " + ThrEnemiesVsPlayer + " distinct enemy countries at once within the first " + ThrPlayerWindowDays + " days |");
        sb.AppendLine("| P2 | Dead economy | money income <= 0 for more than " + ThrZeroIncomeDays + " days in a row (alive country) |");
        sb.AppendLine("| P3 | Divisions stuck | a move order but the same tile for more than " + ThrStuckDays + " days, not in battle |");
        sb.AppendLine("| P4 | AI ignores supply points | AI at war for " + ThrNoSupplyDays + "+ days, money >= 2 x point cost, and one specific own war-border region (next to an enemy-held tile) stays without a supply point for more than " + ThrNoSupplyDays + " days although limits allow one (weekly samples) |");
        sb.AppendLine("| P5 | Early elimination | any country eliminated within the first " + ThrEliminatedDays + " days |");
        sb.AppendLine("| P6 | Peacetime attrition (added after the first run, see analysis) | more than " + ThrPeaceLosses + " divisions destroyed while their country was at peace (nothing to fight: out-of-supply starvation) |");
        sb.AppendLine("| P7 | Suicidal war (added with the AI war evaluation) | an AI-declared war in which the declarer loses more than " + ThrSuicideLossPercent + " % of its divisions (counted at the declaration) within " + ThrSuicideDays + " days (or until the war ends) and never holds a region-worth (average tiles per region) of enemy-owned tiles |");
        sb.AppendLine();

        sb.AppendLine("## Summary per seed");
        sb.AppendLine();
        sb.AppendLine("| seed | first war (day) | wars/year | tiles changed hands/year | regions annexed/year | out of supply (all / at war) | stuck division-days (P3) | eliminated | s per game year | flags |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        foreach (var r in results)
            sb.AppendLine("| " + r.Seed + " | " + (r.FirstWarDay < 0 ? "none" : "day " + r.FirstWarDay + ": " + r.FirstWar) + " | " + string.Join(" / ", r.WarsPerYear) + " | " + string.Join(" / ", r.TilesPerYear)
                + " | " + string.Join(" / ", r.RegionsPerYear) + " | " + (r.SupplyOutShare * 100).ToString("0.0") + "% / " + (r.SupplyOutShareAtWar * 100).ToString("0.0") + "%" + " | " + r.A.Sum(x => x.StuckUnitDays)
                + " | " + (r.Defeated.Count == 0 ? "-" : string.Join("; ", r.Defeated)) + " | " + string.Join(" / ", r.MsPerYear.Select(m => (m / 1000.0).ToString("0.0"))) + " | " + r.Flags.Count + " |");
        sb.AppendLine();
        sb.AppendLine("Wars/year, tiles/year and s/year list years 1..N. 'Tiles changed hands' counts every controller change (also the reset after a white peace and annexation of whole regions).");
        sb.AppendLine();

        RenderWars(sb, results, years);
        RenderAttackers(sb, results, years);
        RenderConquests(sb, results, years);

        foreach (var r in results)
        {
            sb.AppendLine("## Seed " + r.Seed + " (scenario seed " + r.ScenarioSeed + ")");
            sb.AppendLine();
            sb.AppendLine("Wars declared " + r.Declared + " (" + r.Cascades + " of them pulled allies in, " + r.Joined + " join events); average attacker side size " + r.AvgSidesAttackers.ToString("0.00") + ".");
            sb.AppendLine();
            sb.AppendLine("| country | wars attacked / defended | divisions lost (in peace) | disbanded | supply points built | money min / med / max | manpower min / med / max | longest zero-income | stuck divisions | max enemies d1-90 |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
            foreach (var a in r.A)
            {
                sb.AppendLine("| " + a.Tag + " | " + a.WarsAttacked + " / " + a.WarsDefended + " | " + a.Lost + " (" + a.LostInPeace + ") | " + a.Disbanded + " | " + a.SpBuilt
                    + " | " + a.YearMoney.Min() / Fx.One + " / " + Median(a.YearMoney) / Fx.One + " / " + a.YearMoney.Max() / Fx.One
                    + " | " + a.YearManpower.Min() + " / " + Median(a.YearManpower) + " / " + a.YearManpower.Max()
                    + " | " + a.ZeroIncomeMax + " d | " + a.StuckUnits + " (max " + a.StuckMax + " d) | " + a.MaxEnemiesFirst90 + " |");
            }
            sb.AppendLine();
            sb.AppendLine("Money / manpower min, median, max are over the " + years + " year-end values of that country.");
            sb.AppendLine();
            sb.AppendLine("First war declarations (with the AI reason string and both sides after alliances joined):");
            sb.AppendLine();
            sb.AppendLine("```");
            foreach (var l in r.Declarations) sb.AppendLine(l);
            if (r.Declarations.Count == 0) sb.AppendLine("(no wars)");
            sb.AppendLine("```");
            sb.AppendLine();
            if (r.Flags.Count > 0) { sb.AppendLine("**Flags (thresholds above):**"); sb.AppendLine(); foreach (var f in r.Flags) sb.AppendLine("- " + f); sb.AppendLine(); }
            else { sb.AppendLine("No threshold exceeded."); sb.AppendLine(); }
        }

        sb.AppendLine("## Passive-player probe (\"everyone attacks me\")");
        sb.AppendLine();
        sb.AppendLine("Each country in turn is a human who issues no command at all (`IsAI = false`), " + probeDays + " days. This is the closest headless model of a player who is looking at the map at speed 5. Per cell: first day a country is at war with them / enemy countries at once in the first " + ThrPlayerWindowDays + " days (E90) / most enemies at once in the whole probe (E) / wars they were part of.");
        sb.AppendLine();
        sb.Append("| country |");
        for (int i = 0; i < probes.Count; i++) sb.Append(" seed " + i + " |");
        sb.AppendLine();
        sb.Append("|---|");
        for (int i = 0; i < probes.Count; i++) sb.Append("---|");
        sb.AppendLine();
        int nc = probes[0].Count;
        for (int c = 0; c < nc; c++)
        {
            sb.Append("| " + probes[0][c].Tag + " |");
            foreach (var pr in probes)
            {
                var p = pr[c];
                sb.Append(" " + (p.Day1War < 0 ? "no war" : "d" + p.Day1War + " by " + p.Attacker) + "; E90=" + p.MaxEnemies90 + ", E=" + p.MaxEnemies365 + ", wars " + p.WarsAgainst365 + (p.DefeatedDay > 0 ? ", **eliminated d" + p.DefeatedDay + "**" : "") + " |");
            }
            sb.AppendLine();
        }
        sb.AppendLine();
        int over = probes.Sum(pr => pr.Count(p => p.MaxEnemies90 > ThrEnemiesVsPlayer));
        int total = probes.Sum(pr => pr.Count);
        sb.AppendLine("P1 for a passive player: " + over + " of " + total + " (country, seed) cases exceed " + ThrEnemiesVsPlayer + " simultaneous enemies in the first " + ThrPlayerWindowDays + " days.");
        int early = probes.Sum(pr => pr.Count(p => p.Day1War >= 0));
        sb.AppendLine("Passive players attacked at all within " + probeDays + " days: " + early + " of " + total + ". Median first-war day (of those attacked): "
            + (early == 0 ? "-" : probes.SelectMany(pr => pr).Where(p => p.Day1War >= 0).Select(p => (long)p.Day1War).OrderBy(x => x).ElementAt(early / 2).ToString()) + ".");
        sb.AppendLine();
        sb.AppendLine("First-war reasons seen in the probe (first 20 distinct):");
        sb.AppendLine();
        sb.AppendLine("```");
        foreach (var l in probes.SelectMany(pr => pr).Where(p => p.Day1War >= 0).Select(p => p.Tag + " <- " + p.Attacker + ": " + p.FirstReason).Distinct().Take(20)) sb.AppendLine(l);
        sb.AppendLine("```");
        sb.AppendLine();

        string notes = Path.Combine("Tools", "headless", "balance_notes.md");
        if (File.Exists(notes)) { sb.AppendLine("---"); sb.AppendLine(); sb.AppendLine(File.ReadAllText(notes)); }
        return sb.ToString();
    }
}
