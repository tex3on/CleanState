using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// AI farm lock probe: while an AI country's FoodBalance < 0 it builds only farms (AISystem). For chosen countries and seeds: days in that mode,
// longest streak, buildings completed per type, farms queued, and whether the balance ever turned >= 0.
// Usage: dotnet run -c Release --project Tools/headless/FarmLock.csproj -- [tags=GRE,TAR,TUG,HOT] [seeds=5] [years=5]
public static class FarmLockProbe
{
    public static int Main(string[] args)
    {
        var tags = (args.Length > 0 ? args[0] : "GRE,TAR,TUG,HOT").Split(',');
        int seeds = args.Length > 1 ? int.Parse(args[1]) : 5, years = args.Length > 2 ? int.Parse(args[2]) : 5;
        string data = Environment.GetEnvironmentVariable("GS_DATA") ?? "Assets/StreamingAssets/Data";
        var db = DataLoader.LoadDatabase(data);
        MapData map; var sc = DataLoader.LoadScenario(data, "zemlya", out map);
        ulong baseSeed = sc.Seed;
        Console.WriteLine("| tag | seed | lock days | longest streak | first >=0 day | days >=0 | farms done | other done | farms queued max | worst deficit % of consumption | deficit % at end |");
        Console.WriteLine("|---|---|---|---|---|---|---|---|---|---|---|");
        var tot = new Dictionary<string, int[]>();
        for (int i = 0; i < seeds; i++)
        {
            sc.Seed = baseSeed + (ulong)i * 7919UL;
            var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
            var idx = tags.Select(t => st.Countries.FindIndex(c => c.Tag == t)).ToArray();
            int n = tags.Length;
            int[] lockD = new int[n], streak = new int[n], maxStreak = new int[n], first = new int[n], pos = new int[n], farms = new int[n], other = new int[n], qmax = new int[n];
            double[] worst = new double[n], last = new double[n];
            for (int k = 0; k < n; k++) first[k] = -1;
            long perM = Fx.FromDouble(db.Rules.FoodPerMillionPeople);
            for (int d = 0; d < years * 365; d++)
            {
                sim.Tick();
                foreach (var ev in sim.Events) if (ev.Type == SimEventType.BuildingCompleted)
                    for (int k = 0; k < n; k++) if (ev.Country == idx[k]) { if (ev.Text == "farm") farms[k]++; else other[k]++; }
                for (int k = 0; k < n; k++)
                {
                    if (idx[k] < 0) continue; var c = st.Countries[idx[k]]; if (!c.Alive) continue;
                    var f = Economy.Food(sim, idx[k]);
                    long cons = Fx.Mul(perM, f.Population * Fx.One / 1000000); if (cons <= 0) cons = 1;
                    double pct = c.FoodBalance < 0 ? 100.0 * -c.FoodBalance / cons : 0; last[k] = pct; if (pct > worst[k]) worst[k] = pct;
                    if (c.FoodBalance < 0) { lockD[k]++; streak[k]++; if (streak[k] > maxStreak[k]) maxStreak[k] = streak[k]; }
                    else { streak[k] = 0; pos[k]++; if (first[k] < 0) first[k] = d; }
                    int q = c.Construction.Count(it => it.Building == "farm"); if (q > qmax[k]) qmax[k] = q;
                }
            }
            for (int k = 0; k < n; k++)
                Console.WriteLine("| " + tags[k] + " | " + i + " | " + lockD[k] + " | " + maxStreak[k] + " | " + first[k] + " | " + pos[k] + " | " + farms[k] + " | " + other[k] + " | " + qmax[k] + " | " + worst[k].ToString("F1") + " | " + last[k].ToString("F1") + " |");
        }
        return 0;
    }
}
