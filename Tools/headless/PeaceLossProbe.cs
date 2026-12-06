using System; using System.Collections.Generic; using System.Linq; using GS.Core;

// Where do divisions die in peace (balance flag P6)? 10 seeds x 5 years, all AI; for every division destroyed while its country is at peace: where it stood (region, owner and
// controller of the tile), whether it was supplied, strength, whether it had a direction / an army. `hubs` = the scenario as it is, `nohubs` = without the start hubs (the baseline).
// bash Tools/headless/run_tests.sh peaceloss [hubs|nohubs] [seeds]. Divisions disbanded by the AI for budget reasons also show up here (supplied, strength 100).
public static class PeaceLossProbe {
  public static int Main(string[] args) {
    string data = Environment.GetEnvironmentVariable("GS_DATA");
    bool nohubs = args.Length > 0 && args[0] == "nohubs"; int seeds = args.Length > 1 ? int.Parse(args[1]) : 10; int days = 1825; bool dbg = Environment.GetEnvironmentVariable("GS_PL_DEBUG") == "1";   // GS_PL_DEBUG=1: the exact day, unsupplied days, path length, organization and tile of every loss
    var db = DataLoader.LoadDatabase(data); MapData map; var sc = DataLoader.LoadScenario(data, "zemlya", out map);
    ulong baseSeed = sc.Seed; if (nohubs) sc.SupplyPoints.Clear();
    for (int i = 0; i < seeds; i++) {
      sc.Seed = baseSeed + (ulong)i * 7919UL;
      var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
      var snap = new Dictionary<int, string>(); var causes = new Dictionary<string,int>();
      for (int d = 0; d < days; d++) {
        snap.Clear();
        foreach (var u in st.Units) snap[u.Id] = st.Countries[u.Owner].Tag + "|" + (st.Tiles[u.Tile].Region >= 0 ? st.Regions[st.Tiles[u.Tile].Region].Id : "-") + "|own=" + (st.Tiles[u.Tile].Owner >= 0 ? st.Countries[st.Tiles[u.Tile].Owner].Tag : "-") + "|ctrl=" + (st.Tiles[u.Tile].Controller >= 0 ? st.Countries[st.Tiles[u.Tile].Controller].Tag : "-") + "|sup=" + u.Supplied + "|str=" + (u.Strength / 1000 / 20 * 20) + "|dir=" + (u.Direction != 0) + "|grp=" + (u.Group != 0) + (dbg ? "|unsuppliedDays=" + u.UnsuppliedDays + "|path=" + u.Path.Count + "|org=" + (u.Organization / 1000) + "|tile=" + u.Tile : "");
        sim.Tick();
        foreach (var e in sim.Events) if (e.Type == SimEventType.UnitDestroyed && e.Country >= 0) {
          bool war = st.Wars.Any(w => w.Attackers.Contains(e.Country) || w.Defenders.Contains(e.Country));
          if (war) continue;
          string info; snap.TryGetValue(e.Other, out info); string k = (info ?? "?") + (dbg ? " day" + d : " day" + (d / 100 * 100));
          int n; causes.TryGetValue(k, out n); causes[k] = n + 1;
        }
      }
      Console.WriteLine((nohubs ? "BASE" : "HUBS") + " seed " + i + " peace losses: " + causes.Values.Sum());
      foreach (var kv in causes.OrderByDescending(x => x.Value).Take(6)) if (kv.Value >= 1) Console.WriteLine("     " + kv.Value + " x " + kv.Key);
    }
    return 0;
  }
}
