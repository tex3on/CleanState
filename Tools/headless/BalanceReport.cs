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

    sealed class SeedResult
    {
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
        int days = years * 365;
        for (int d = 0; d < days; d++)
        {
            sim.Tick();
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
                        if (war != null) { sidesSum += war.Attackers.Count; if (war.Attackers.Count + war.Defenders.Count > 2) r.Cascades++; }
                        break;
                    case SimEventType.TileControllerChanged: tilesY++; break;
                    case SimEventType.RegionOwnerChanged: regionsY++; break;
                    case SimEventType.UnitDestroyed:
                        if (disbandedNow.Contains(ev.Country)) r.A[ev.Country].Disbanded++;
                        else { r.A[ev.Country].Lost++; if (!sim.IsAtAnyWar(ev.Country)) r.A[ev.Country].LostInPeace++; }
                        break;
                    case SimEventType.SupplyPointBuilt: r.A[ev.Country].SpBuilt++; break;
                    case SimEventType.CountryDefeated:
                        r.A[ev.Country].FirstDefeatDay = d + 1;
                        r.Defeated.Add(st.Date + " (day " + (d + 1) + ") " + st.Countries[ev.Country].Tag);
                        break;
                }
            }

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
                    if (stuck > ThrStuckDays) { a.StuckUnitDays++; if (unitStuck.Add(u.Id)) a.StuckUnits++; }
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
        return r;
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
