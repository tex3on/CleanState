using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// The warning for a manual order to a tile without supply (OrderSupply): when it fires, when it does not, and that "organization drops N a day" is true.
// Called from FoundationTest. The country is LAB (human), whose border has supply on only 3 of 79 tiles at the start.
public static class OrderSupplyTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    static bool Land(Simulation sim, int t) { return !sim.Db.Terrains[sim.State.Tiles[t].Terrain].IsWater; }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[order warning: a manual order to a tile without supply]");
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        var lab = st.Countries.First(c => c.Tag == "LAB"); int a = lab.Index;
        st.PlayerCountry = a; lab.IsAI = false; lab.AutoCover = false;
        var u1 = sim.Cache.UnitsAt(st.Regions[lab.CapitalRegion].CityTile).First(u => u.Owner == a);
        var u2 = sim.Cache.UnitsAt(st.Regions[lab.CapitalRegion].CityTile).Last(u => u.Owner == a);

        // own tiles that are not supplied / supplied, reachable over own land from the division (found after the first tick: the supply map)
        Func<int, bool> reach = t => { var p = sim.Paths.FindPath(a, u1.Tile, t); return p != null && p.Count > 0 && p.All(x => st.Tiles[x].Controller == a); };
        Check(!OrderSupply.NoSupply(sim, a, 0) && OrderSupply.UnsuppliedEnds(sim, a, new List<int> { u1.Id }).Count == 0, "day 0, supply map not built yet: no warning (unknown is not 'no supply')");
        sim.Tick();
        int bad = -1, bad2 = -1, good = -1;
        for (int t = 0; t < st.Tiles.Length; t++)
        {
            if (st.Tiles[t].Controller != a || st.Tiles[t].Owner != a || !Land(sim, t) || !db.Terrains[st.Tiles[t].Terrain].Passable) continue;
            bool sup = sim.Cache.IsSupplied(a, t), nbSup = false;
            for (int d = 0; d < TileGraph.MaxDegree && !nbSup; d++) { int nb = sim.Graph.Neighbor(t, d); if (nb >= 0 && sim.Cache.IsSupplied(a, nb)) nbSup = true; }   // a division next to supply is supplied
            if (sup && good < 0 && t != u1.Tile && sim.Graph.Distance(u1.Tile, t) >= 2 && reach(t)) good = t;
            if (!sup && !nbSup && sim.Graph.Distance(u1.Tile, t) >= 2 && reach(t)) { if (bad < 0) bad = t; else if (bad2 < 0 && t != bad) bad2 = t; }
        }
        Check(good >= 0 && bad >= 0 && bad2 >= 0, "found a supplied tile (" + good + ") and two unsupplied own tiles (" + bad + ", " + bad2 + ")");
        if (good < 0 || bad < 0 || bad2 < 0) return fails;

        Func<int, int, string> order = (id, target) => sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = a, UnitIds = new List<int> { id }, TargetTile = target });
        Func<IList<int>, List<int>> warn = ids => OrderSupply.UnsuppliedEnds(sim, a, ids);

        // supplied destination: nothing to say
        Check(order(u1.Id, good) == null && warn(new List<int> { u1.Id }).Count == 0, "order to a supplied tile: no warning");
        // unsupplied destination: the order is accepted (not blocked) and the tile is reported
        string err = order(u1.Id, bad);
        var w = warn(new List<int> { u1.Id });
        Check(err == null && u1.Pinned && u1.Path.Count > 0 && u1.Path[u1.Path.Count - 1] == bad, "order to an unsupplied tile is accepted, not blocked (" + (err ?? "ok") + ")");
        Check(w.Count == 1 && w[0] == bad, "the warning names the target tile: " + string.Join(",", w));
        // two divisions, two different unsupplied tiles: both, ascending; two divisions to the same tile: once
        order(u2.Id, bad2);
        var w2 = warn(new List<int> { u1.Id, u2.Id });
        Check(w2.Count == 2 && w2[0] < w2[1] && w2.Contains(bad) && w2.Contains(bad2), "two unsupplied destinations: both tiles, ascending (" + string.Join(",", w2) + ")");
        order(u2.Id, bad);
        Check(warn(new List<int> { u1.Id, u2.Id }).SequenceEqual(new[] { bad }), "two divisions to the same unsupplied tile: reported once");
        // mixed order: one supplied, one not: only the unsupplied one
        order(u2.Id, good);
        Check(warn(new List<int> { u1.Id, u2.Id }).SequenceEqual(new[] { bad }), "one supplied and one unsupplied destination: only the unsupplied tile");
        // a division that does not take the order is not reported; foreign ids are ignored
        Check(warn(new List<int> { 987654321 }).Count == 0, "unknown division ids are ignored");
        // the AI is never warned (the rule is for people)
        lab.IsAI = true; Check(warn(new List<int> { u1.Id }).Count == 0, "an AI country gets no warning"); lab.IsAI = false;

        // ground we do not hold yet: next to supply no warning (an ordinary advance), far from supply a warning
        int nearFoe = -1, farFoe = -1;
        for (int t = 0; t < st.Tiles.Length && (nearFoe < 0 || farFoe < 0); t++)
        {
            int c = st.Tiles[t].Controller; if (c < 0 || c == a || !Land(sim, t) || sim.Allied(a, c)) continue;
            bool next = false; for (int d = 0; d < TileGraph.MaxDegree; d++) { int nb = sim.Graph.Neighbor(t, d); if (nb >= 0 && sim.Cache.IsSupplied(a, nb)) { next = true; break; } }
            if (next && nearFoe < 0) nearFoe = t; else if (!next && farFoe < 0) farFoe = t;
        }
        Check(nearFoe >= 0 && !OrderSupply.NoSupply(sim, a, nearFoe), "foreign tile next to our supply: no warning (it is supplied once taken)");
        Check(farFoe >= 0 && OrderSupply.NoSupply(sim, a, farFoe), "foreign tile with no supplied neighbour: warning");
        Check(OrderSupply.OrgLossPerDay(sim) == "3", "text number = rules.outOfSupplyOrgLossPerDay: " + OrderSupply.OrgLossPerDay(sim));

        // the sentence is true: a division standing on that tile loses that much organization a day
        var st2 = ScenarioBuilder.Build(db, sc, map); st2.Countries[a].IsAI = false; st2.Countries[a].AutoCover = false; var sim2 = ScenarioBuilder.StartGame(db, st2, sc); sim2.Tick();   // a human country: no AI order moves the division
        var d0 = sim2.SpawnUnit(a, st2.Countries[a].Templates[0].Id, bad);
        long org0 = d0.Organization; for (int i = 0; i < 10; i++) sim2.Tick();
        long perDay = (org0 - d0.Organization) / 10; long rule = Fx.FromDouble(db.Rules.OutOfSupplyOrgLossPerDay);
        Check(!sim2.Cache.IsSupplied(a, bad) && perDay >= rule - rule / 10 && perDay <= rule + rule / 2, "a division left on the tile loses " + Fx.Format(perDay, 1) + " organization a day (the text says " + OrderSupply.OrgLossPerDay(sim) + ")");

        Console.WriteLine(fails == 0 ? "  order warning tests OK" : "  order warning tests: " + fails + " FAILED");
        return fails;
    }
}
