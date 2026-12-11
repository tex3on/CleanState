using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GS.Core;

// Cycles balance (week 2 batch, item 9). All countries on AI, Cycles mode, natural tension; N seeds x C cycles, each cycle capped at Y years.
// Per cycle: length in years, wars declared per year, region owner changes per year, the card every country took, scars made, and the
// snowball check: the largest country's share of all owned regions at the end of each cycle (it must not grow by more than 25 % relative per cycle).
//   bash Tools/headless/run_tests.sh cycles [seeds=10] [cycles=3] [capYears=40]   -> Tools/headless/out/cycle_report.md
// One process per seed:  dotnet CycleProbe.dll seed <k> <cycles> <capYears>   writes Tools/headless/out/cycle_seed_<k>.txt
// Merge:                  dotnet CycleProbe.dll report <seeds> <cycles>
public static class CycleProbe
{
    static string Tag = "";
    static readonly HashSet<string> Banned = new HashSet<string>();

    public static int Main(string[] args)
    {
        string data = Environment.GetEnvironmentVariable("GS_DATA") ?? "Assets/StreamingAssets/Data";
        string outDir = Path.Combine("Tools", "headless", "out");
        Directory.CreateDirectory(outDir);
        Tag = Environment.GetEnvironmentVariable("GS_CYCLE_TAG") ?? "";
        var ban = Environment.GetEnvironmentVariable("GS_BAN_CARDS");   // diagnosis only: these cards are taken away again right after every cycle end
        if (!string.IsNullOrEmpty(ban)) Banned.UnionWith(ban.Split(','));
        if (args.Length > 0 && args[0] == "seed") return RunSeed(data, outDir, int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]));
        return Report(data, outDir, int.Parse(args[1]), int.Parse(args[2]));
    }

    static int RunSeed(string data, string outDir, int k, int cycles, int capYears)
    {
        var db = DataLoader.LoadDatabase(data);
        MapData map; var sc = DataLoader.LoadScenario(data, "zemlya", out map);
        sc.Seed = sc.Seed + (ulong)k * 7919UL;
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        st.GameMode = GameModes.Cycles;
        var sb = new StringBuilder();
        for (int c = 1; c <= cycles; c++)
        {
            int wars = 0, regionChanges = 0, peaces = 0, capits = 0;
            long cap = capYears * 365L, d = 0;
            for (; d < cap && !sim.State.CycleOver; d++)
            {
                sim.Tick();
                foreach (var e in sim.Events)
                {
                    if (e.Type == SimEventType.WarDeclared && !(e.Text != null && e.Text.StartsWith("joined:"))) wars++;
                    else if (e.Type == SimEventType.RegionOwnerChanged) regionChanges++;
                    else if (e.Type == SimEventType.PeaceMade && e.Text != "war_over") peaces++;
                    else if (e.Type == SimEventType.CountryDefeated) capits++;
                }
            }
            bool capped = !sim.State.CycleOver;
            if (capped) Cycles.EndCycle(sim);   // the cap: end it by hand so the next cycle still runs (reported as capped)
            if (Banned.Count > 0) foreach (var cs in sim.State.Countries) cs.Legacy.RemoveAll(l => Banned.Contains(l.Id));
            var s = sim.State; var rec = s.CycleHistory[s.CycleHistory.Count - 1];
            int owned = rec.Countries.Sum(x => x.RegionsEnd), top = rec.Countries.Max(x => x.RegionsEnd);
            int topIdx = Enumerable.Range(0, rec.Countries.Count).First(i => rec.Countries[i].RegionsEnd == top);
            double years = rec.Days / 365.0;
            sb.Append("cycle ").Append(c).Append(' ').Append(years.ToString("0.00")).Append(' ').Append(wars).Append(' ').Append(regionChanges).Append(' ').Append(peaces).Append(' ').Append(capits)
              .Append(' ').Append(top).Append(' ').Append(owned).Append(' ').Append(s.Countries[topIdx].Tag).Append(' ').Append(rec.NewBattleScars).Append(' ').Append(rec.NewFrontierScars).Append(' ').Append(capped ? 1 : 0).Append('\n');
            for (int i = 0; i < rec.Countries.Count; i++)
                sb.Append("card ").Append(c).Append(' ').Append(s.Countries[i].Tag).Append(' ').Append(rec.Countries[i].Style).Append(' ').Append(rec.Countries[i].Card ?? "-").Append(' ').Append(rec.Countries[i].Replaced ?? "-")
                  .Append(' ').Append(rec.Countries[i].RegionsStart).Append(' ').Append(rec.Countries[i].RegionsEnd).Append(' ').Append(rec.Countries[i].RegionsConquered).Append(' ').Append(rec.Countries[i].Buildings)
                  .Append(' ').Append(rec.Countries[i].PeaceDeals).Append(' ').Append(rec.Countries[i].Alliances).Append('\n');
            Console.WriteLine("[cycles] seed " + k + " cycle " + c + ": " + years.ToString("0.0") + " y, wars " + wars + ", regions " + regionChanges + ", top " + s.Countries[topIdx].Tag + " " + top + "/" + owned + (capped ? " (capped)" : ""));
            if (c < cycles) sim = Cycles.Rebuild(db, sc, map, s);
        }
        File.WriteAllText(Path.Combine(outDir, "cycle_seed_" + Tag + k + ".txt"), sb.ToString());
        return 0;
    }

    static int Report(string data, string outDir, int seeds, int cycles)
    {
        var rows = new List<string[]>(); var cards = new List<string[]>();
        for (int k = 0; k < seeds; k++)
        {
            string f = Path.Combine(outDir, "cycle_seed_" + Tag + k + ".txt");
            if (!File.Exists(f)) { Console.WriteLine("missing " + f); continue; }
            foreach (var line in File.ReadAllLines(f))
            {
                var p = line.Split(' ');
                if (p[0] == "cycle") rows.Add(new[] { k.ToString() }.Concat(p.Skip(1)).ToArray());
                else if (p[0] == "card") cards.Add(new[] { k.ToString() }.Concat(p.Skip(1)).ToArray());
            }
        }
        var sb = new StringBuilder();
        sb.Append("# Cycles balance (week 2, item 9)\n\n").Append(seeds).Append(" seeds x ").Append(cycles).Append(" cycles, all AI, Cycles mode, natural tension. `run_tests.sh cycles`.\n\n");
        sb.Append("## Per cycle (median over seeds; min..max)\n\n| cycle | length, years | wars / year | region changes / year | peace deals | capitulations | largest share of regions | battlefield / frontier scars | capped |\n|---|---|---|---|---|---|---|---|---|\n");
        for (int c = 1; c <= cycles; c++)
        {
            var r = rows.Where(x => x[1] == c.ToString()).ToList(); if (r.Count == 0) continue;
            var len = r.Select(x => D(x[2])).ToList();
            var wpy = r.Select(x => D(x[3]) / Math.Max(0.1, D(x[2]))).ToList();
            var rpy = r.Select(x => D(x[4]) / Math.Max(0.1, D(x[2]))).ToList();
            var share = r.Select(x => D(x[7]) / Math.Max(1, D(x[8]))).ToList();
            sb.Append("| ").Append(c).Append(" | ").Append(Stat(len, "0.0")).Append(" | ").Append(Stat(wpy, "0.00")).Append(" | ").Append(Stat(rpy, "0.0")).Append(" | ")
              .Append(Stat(r.Select(x => D(x[5])).ToList(), "0")).Append(" | ").Append(Stat(r.Select(x => D(x[6])).ToList(), "0")).Append(" | ").Append(Stat(share.Select(v => v * 100).ToList(), "0.0")).Append(" % | ")
              .Append(Stat(r.Select(x => D(x[10])).ToList(), "0")).Append(" / ").Append(Stat(r.Select(x => D(x[11])).ToList(), "0")).Append(" | ").Append(r.Count(x => x[12] == "1")).Append(" |\n");
        }
        sb.Append("\n## Snowball check: largest country's share of all owned regions at the end of each cycle\n\n| seed |");
        for (int c = 1; c <= cycles; c++) sb.Append(" cycle ").Append(c).Append(" |");
        sb.Append(" growth 1->2 | growth 2->3 | over 25 % |\n|---|");
        for (int c = 1; c <= cycles + 3; c++) sb.Append("---|");
        sb.Append('\n');
        int over = 0;
        for (int k = 0; k < seeds; k++)
        {
            var r = rows.Where(x => x[0] == k.ToString()).OrderBy(x => int.Parse(x[1])).ToList(); if (r.Count == 0) continue;
            sb.Append("| ").Append(k).Append(" |");
            var sh = r.Select(x => D(x[7]) / Math.Max(1, D(x[8]))).ToList();
            for (int i = 0; i < r.Count; i++) sb.Append(' ').Append((sh[i] * 100).ToString("0.0")).Append(" % ").Append(r[i][9]).Append(" |");
            bool bad = false;
            for (int i = 1; i < 3; i++)
            {
                if (i < sh.Count) { double g = sh[i] / sh[i - 1] - 1; if (g > 0.25) bad = true; sb.Append(' ').Append((g >= 0 ? "+" : "")).Append((g * 100).ToString("0")).Append(" % |"); }
                else sb.Append(" - |");
            }
            if (bad) over++;
            sb.Append(bad ? " **yes** |" : " no |").Append('\n');
        }
        sb.Append("\nSeeds over the 25 % rule: ").Append(over).Append(" of ").Append(seeds).Append(".\n");
        sb.Append("\n## Cards taken (all seeds; by the end of which cycle)\n\n| card | style | cycle 1 | cycle 2 | cycle 3 | total |\n|---|---|---|---|---|---|\n");
        foreach (var id in Legacy.Cards)
        {
            sb.Append("| ").Append(id).Append(" | ").Append(Legacy.StyleOf(id));
            int tot = 0;
            for (int c = 1; c <= 3; c++) { int n = cards.Count(x => x[1] == c.ToString() && x[4] == id); tot += n; sb.Append(" | ").Append(c <= cycles ? n.ToString() : "-"); }
            sb.Append(" | ").Append(tot).Append(" |\n");
        }
        sb.Append("\n## Play styles found (country-cycles)\n\n| style | cycle 1 | cycle 2 | cycle 3 |\n|---|---|---|---|\n");
        foreach (var stl in Legacy.Styles) { sb.Append("| ").Append(stl); for (int c = 1; c <= 3; c++) sb.Append(" | ").Append(cards.Count(x => x[1] == c.ToString() && x[3] == stl)); sb.Append(" |\n"); }
        sb.Append("\n## Card holders vs the rest (regions at the end of the NEXT cycle minus at its start; country-cycles)\n\n| card | holders | mean region change | others' mean |\n|---|---|---|---|\n");
        foreach (var id in Legacy.Cards)
        {
            var hold = new List<double>(); var rest = new List<double>();
            for (int k = 0; k < seeds; k++)
                for (int c = 2; c <= cycles; c++)
                {
                    var held = new HashSet<string>(cards.Where(x => x[0] == k.ToString() && int.Parse(x[1]) < c && x[4] == id).Select(x => x[2]));
                    foreach (var x in cards.Where(x => x[0] == k.ToString() && x[1] == c.ToString()))
                        (held.Contains(x[2]) ? hold : rest).Add(D(x[7]) - D(x[6]));
                }
            sb.Append("| ").Append(id).Append(" | ").Append(hold.Count).Append(" | ").Append(hold.Count > 0 ? hold.Average().ToString("+0.0;-0.0") : "-").Append(" | ").Append(rest.Count > 0 ? rest.Average().ToString("+0.0;-0.0") : "-").Append(" |\n");
        }
        File.WriteAllText(Path.Combine(outDir, "cycle_report" + Tag + ".md"), sb.ToString());
        Console.WriteLine(sb.ToString());
        return 0;
    }

    static double D(string s) { return double.Parse(s, System.Globalization.CultureInfo.InvariantCulture); }
    static string Stat(List<double> v, string fmt)
    {
        var o = v.OrderBy(x => x).ToList();
        double med = o.Count % 2 == 1 ? o[o.Count / 2] : (o[o.Count / 2 - 1] + o[o.Count / 2]) / 2;
        return med.ToString(fmt, System.Globalization.CultureInfo.InvariantCulture) + " (" + o[0].ToString(fmt, System.Globalization.CultureInfo.InvariantCulture) + ".." + o[o.Count - 1].ToString(fmt, System.Globalization.CultureInfo.InvariantCulture) + ")";
    }
}
