using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GS.Core;

// World tension calibration (week 1 batch, item 3). All countries on AI, N seeds x Y game years; per seed the day each threshold
// (25 / 50 / 75 / 100) is first reached and the sum of every cause. Seeds run in parallel processes:
//   bash Tools/headless/run_tests.sh tension [seeds=10] [years=25]   -> Tools/headless/out/tension_report.md
// One process per seed:  dotnet run ... -- seed <k> <years>   writes Tools/headless/out/tension_seed_<k>.txt
// Merge:                  dotnet run ... -- report <seeds> <years>
public static class TensionProbe
{
    static readonly int[] Thresholds = { 25, 50, 75, 100 };

    public static int Main(string[] args)
    {
        string data = Environment.GetEnvironmentVariable("GS_DATA") ?? "Assets/StreamingAssets/Data";
        string outDir = Path.Combine("Tools", "headless", "out");
        Directory.CreateDirectory(outDir);
        string mode = args.Length > 0 ? args[0] : "report";
        if (mode == "seed") return RunSeed(data, outDir, int.Parse(args[1]), int.Parse(args[2]));
        return Report(data, outDir, int.Parse(args[1]), int.Parse(args[2]));
    }

    static int RunSeed(string data, string outDir, int k, int years)
    {
        var db = DataLoader.LoadDatabase(data);
        MapData map; var sc = DataLoader.LoadScenario(data, "zemlya", out map);
        sc.Seed = sc.Seed + (ulong)k * 7919UL;
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        var first = new long[Thresholds.Length]; for (int i = 0; i < first.Length; i++) first[i] = -1;
        var causes = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int lastLog = 0; long peak = 0; var yearly = new List<long>();
        long days = years * 365L;
        var tl = new StringBuilder();   // the cause timeline of this seed: tension has no effect on the game, so any weights can be replayed on it (tension_fit.py)
        tl.Append("# day wars peaces regions capitulations capitals foodShortRegions(1st of month) worldAtWar\n");
        for (long d = 0; d < days; d++)
        {
            int before = st.TensionLog.Count; var lastBefore = before > 0 ? st.TensionLog[before - 1] : null;
            bool firstOfMonth = st.Date.Day == 1;
            sim.Tick();
            int food = firstOfMonth ? TensionSystem.FoodShortRegions(sim) : 0;   // what TensionSystem saw at the end of that day (it runs last; nothing changes food after it)
            int w = 0, pc = 0, rg = 0, kp = 0, cp = 0;
            foreach (var e in sim.Events)
            {
                if (e.Type == SimEventType.WarDeclared && !(e.Text != null && e.Text.StartsWith("joined:"))) w++;
                else if (e.Type == SimEventType.PeaceMade && e.Text != "war_over") pc++;
                else if (e.Type == SimEventType.RegionOwnerChanged) rg++;
                else if (e.Type == SimEventType.CountryDefeated) kp++;
            }
            cp = CapitalsToday(sim);
            if (w + pc + rg + kp + cp + food > 0 || st.Wars.Count == 0) tl.Append(d).Append(' ').Append(w).Append(' ').Append(pc).Append(' ').Append(rg).Append(' ').Append(kp).Append(' ').Append(cp).Append(' ').Append(food).Append(' ').Append(st.Wars.Count > 0 ? 1 : 0).Append('\n');
            // causes added this tick (the log keeps 10: find where the new ones start by reference)
            int startNew = 0;
            if (lastBefore != null) { int idx = st.TensionLog.LastIndexOf(lastBefore); startNew = idx >= 0 ? idx + 1 : 0; }
            for (int i = startNew; i < st.TensionLog.Count; i++) { var c = st.TensionLog[i]; long v; causes.TryGetValue(c.Key, out v); causes[c.Key] = v + c.Amount; int n; counts.TryGetValue(c.Key, out n); counts[c.Key] = n + 1; }
            long t = st.Tension;
            if (t > peak) peak = t;
            for (int i = 0; i < Thresholds.Length; i++) if (first[i] < 0 && t >= Thresholds[i] * Fx.One) first[i] = st.Tick;
            if (d % 365 == 364) yearly.Add(t);
            lastLog = st.TensionLog.Count;
        }
        var sb = new StringBuilder();
        sb.Append("seed ").Append(k).Append('\n');
        sb.Append("first ").Append(string.Join(",", first)).Append('\n');
        sb.Append("yearly ").Append(string.Join(",", yearly.Select(x => Fx.Format(x, 0)))).Append('\n');
        sb.Append("peak ").Append(Fx.Format(peak, 1)).Append('\n');
        foreach (var kv in causes) sb.Append("cause ").Append(kv.Key).Append(' ').Append(Fx.Format(kv.Value, 1)).Append(' ').Append(counts[kv.Key]).Append('\n');
        File.WriteAllText(Path.Combine(outDir, "tension_seed_" + k + ".txt"), sb.ToString());
        File.WriteAllText(Path.Combine(outDir, "tension_timeline_" + k + ".txt"), tl.ToString());
        Console.WriteLine("[tension] seed " + k + " first " + string.Join(",", first) + " peak " + Fx.Format(peak, 1));
        return 0;
    }

    /// <summary>Capital city tiles taken by an enemy today (the TileControllerChanged rule of TensionSystem.Consume).</summary>
    static int CapitalsToday(Simulation sim)
    {
        var s = sim.State; int n = 0;
        foreach (var e in sim.Events)
        {
            if (e.Type != SimEventType.TileControllerChanged || e.Country < 0 || e.Other < 0) continue;
            int reg = s.Tiles[e.Other].Region;
            if (reg < 0 || s.Regions[reg].CityTile != e.Other) continue;
            int owner = s.Regions[reg].Owner;
            if (owner >= 0 && owner != e.Country && s.Countries[owner].CapitalRegion == reg) n++;
        }
        return n;
    }

    static string Year(long day) { return day < 0 ? "never" : (day / 365.0).ToString("0.0"); }

    static int Report(string data, string outDir, int seeds, int years)
    {
        var db = DataLoader.LoadDatabase(data); var r = db.Rules;
        var firsts = new List<long[]>(); var causeSum = new SortedDictionary<string, double>(StringComparer.Ordinal); var causeN = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var sb = new StringBuilder();
        sb.Append("# World tension calibration\n\n");
        sb.Append(seeds).Append(" seeds x ").Append(years).Append(" game years, every country on AI. Day = game days from the start (365 per year).\n\n");
        sb.Append("Weights (rules.json): war declared +").Append(r.TensionWarDeclared).Append(", region annexed / transferred +").Append(r.TensionRegionTransferred)
          .Append(", capital captured +").Append(r.TensionCapitalCaptured).Append(", capitulation +").Append(r.TensionCapitulation)
          .Append(", food deficit +").Append(r.TensionFoodDeficitRegion).Append(" per region per month, peace deal -").Append(r.TensionPeace)
          .Append(", decay -").Append(r.TensionDecayPerDay).Append(" per day without war.\n\n");
        sb.Append("| seed | 25 | 50 | 75 | 100 | peak | value at the end of each year |\n|---|---|---|---|---|---|---|\n");
        for (int k = 0; k < seeds; k++)
        {
            string path = Path.Combine(outDir, "tension_seed_" + k + ".txt");
            if (!File.Exists(path)) { sb.Append("| ").Append(k).Append(" | missing |\n"); continue; }
            var lines = File.ReadAllLines(path);
            var f = lines.First(l => l.StartsWith("first ")).Substring(6).Split(',').Select(long.Parse).ToArray();
            firsts.Add(f);
            string yearly = lines.First(l => l.StartsWith("yearly ")).Substring(7), peak = lines.First(l => l.StartsWith("peak ")).Substring(5);
            sb.Append("| ").Append(k);
            foreach (var x in f) sb.Append(" | ").Append(x < 0 ? "never" : x + " (y" + Year(x) + ")");
            sb.Append(" | ").Append(peak).Append(" | ").Append(yearly).Append(" |\n");
            foreach (var l in lines.Where(l => l.StartsWith("cause ")))
            {
                var p = l.Split(' ');
                double v; causeSum.TryGetValue(p[1], out v); causeSum[p[1]] = v + double.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture);
                int n; causeN.TryGetValue(p[1], out n); causeN[p[1]] = n + int.Parse(p[3]);
            }
        }
        sb.Append("\n**Median day of reaching each threshold** (never = counted as later than every reached day):\n\n| threshold | median day | median year |\n|---|---|---|\n");
        for (int i = 0; i < Thresholds.Length; i++)
        {
            var xs = firsts.Select(f => f[i] < 0 ? long.MaxValue : f[i]).OrderBy(x => x).ToList();
            long med = xs.Count == 0 ? -1 : (xs.Count % 2 == 1 ? xs[xs.Count / 2] : (xs[xs.Count / 2 - 1] == long.MaxValue || xs[xs.Count / 2] == long.MaxValue ? long.MaxValue : (xs[xs.Count / 2 - 1] + xs[xs.Count / 2]) / 2));
            sb.Append("| ").Append(Thresholds[i]).Append(" | ").Append(med == long.MaxValue ? "never" : med.ToString()).Append(" | ").Append(med == long.MaxValue ? "never" : Year(med)).Append(" |\n");
        }
        sb.Append("\n**Causes summed over all seeds** (points, number of entries):\n\n| cause | points | entries |\n|---|---|---|\n");
        foreach (var kv in causeSum) sb.Append("| ").Append(kv.Key).Append(" | ").Append(kv.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append(" | ").Append(causeN[kv.Key]).Append(" |\n");
        string outPath = Path.Combine(outDir, "tension_report.md");
        File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
        Console.Write(sb.ToString());
        Console.WriteLine("[tension] wrote " + outPath);
        return 0;
    }
}
