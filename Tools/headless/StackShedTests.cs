using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// Idle divisions above the soft stack limit walk to an own supplied tile with room (FrontSystem.ShedOverfull): who moves, who does not, range, determinism.
// Called from FoundationTest. Reuses the border layout of FrontRulesTests (both countries human, no AutoCover unless a test switches it on).
public static class StackShedTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    sealed class Stage { public FrontRulesTests.Layout L; public int Tile; public List<int> Free = new List<int>(); }

    static IEnumerable<int> Nb(Simulation s, int t) { for (int d = 0; d < TileGraph.MaxDegree; d++) { int n = s.Graph.Neighbor(t, d); if (n >= 0) yield return n; } }

    /// <summary>A clean stage: nobody on the map, the supply picture exists, `Tile` = an own supplied tile of A with at least two own supplied neighbours.</summary>
    static Stage Fresh(Database db, ScenarioDef sc, MapData map)
    {
        var L = FrontRulesTests.Build(db, sc, map);
        if (L == null) return null;
        foreach (var u in L.St.Units.ToArray()) L.Sim.DestroyUnit(u);
        L.Sim.Tick();
        var sim = L.Sim; var st = L.St; int a = L.A;
        Func<int, bool> ok = t => st.Tiles[t].Controller == a && sim.Cache.IsSupplied(a, t) && FrontRulesTests.Land(sim, t);
        var stage = new Stage { L = L, Tile = -1 };
        foreach (int t in new[] { L.TA }.Concat(Enumerable.Range(0, st.Tiles.Length)))
        {
            if (!ok(t)) continue;
            var free = Nb(sim, t).Where(ok).ToList();
            if (free.Count < 2) continue;
            stage.Tile = t; stage.Free = free; break;
        }
        return stage.Tile < 0 ? null : stage;
    }

    static List<UnitState> Spawn(Simulation sim, int owner, int tile, int n)
    {
        int tpl = sim.State.Countries[owner].Templates[0].Id;
        var l = new List<UnitState>();
        for (int i = 0; i < n; i++) l.Add(sim.SpawnUnit(owner, tpl, tile));
        return l;
    }

    static List<UnitState> Mine(Simulation sim, int owner) { return sim.State.Units.Where(u => u.Owner == owner).ToList(); }

    // a war-free day count of ticks: the stage countries are at war with each other, but nobody stands near the border
    static void Days(Simulation sim, int n) { for (int i = 0; i < n; i++) sim.Tick(); }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[stack shed: idle divisions on an overfull tile]");
        Check(db.Rules.StackShedMaxSteps == 4, "rule loaded: stackShedMaxSteps " + db.Rules.StackShedMaxSteps);
        var S = Fresh(db, sc, map);
        Check(S != null, "found an own supplied tile with two own supplied neighbours");
        if (S == null) return fails;
        var sim = S.L.Sim; var st = S.L.St; int a = S.L.A; int T = S.Tile;
        st.Countries[a].AutoCover = false;
        int soft = sim.StackSoft(T), hard = sim.StackHard(T);
        Check(soft + 2 <= hard, "the tile takes soft + 2 divisions (soft " + soft + ", hard " + hard + ")");

        // ---- 1. soft + 1 idle divisions on a direction: the lowest id walks to a free supplied neighbour, the rest stay
        var g1 = Spawn(sim, a, T, soft + 1);
        foreach (var u in g1) u.Direction = 999;   // managed by the front system (a stale direction id is fine for a direct call)
        FrontSystem.ShedOverfull(sim);
        var moving = g1.Where(u => u.Path.Count > 0).ToList();
        Check(moving.Count == 1 && moving[0].Id == g1.Min(u => u.Id), "exactly one division is sent, the one with the lowest id (moving " + moving.Count + ")");
        var m = moving.FirstOrDefault();
        if (m != null)
        {
            int dest = m.Path[m.Path.Count - 1];
            Check(st.Tiles[dest].Controller == a && sim.Cache.IsSupplied(a, dest) && !MovementSystem.HasEnemies(sim, a, dest), "destination " + dest + " is ours, supplied, no enemy on it");
            Check(m.Path.Count <= db.Rules.StackShedMaxSteps && m.Path.All(t => st.Tiles[t].Controller == a), "path of " + m.Path.Count + " steps, all on own land (nothing captured)");
            var near = Enumerable.Range(0, st.Tiles.Length).Where(t => sim.Graph.Distance(T, t) <= 5).ToList();   // the rest of the world keeps fighting
            long ctrl = 0; foreach (int t in near) ctrl = ctrl * 31 + st.Tiles[t].Controller;
            Days(sim, 60);
            long ctrl2 = 0; foreach (int t in near) ctrl2 = ctrl2 * 31 + st.Tiles[t].Controller;
            Check(m.Tile == dest && m.Path.Count == 0, "the division arrived on tile " + m.Tile);
            Check(sim.Cache.UnitsAt(T).Count == soft, "the old tile is back at its soft limit (" + sim.Cache.UnitsAt(T).Count + ")");
            Check(sim.Cache.UnitsAt(dest).Count <= sim.StackSoft(dest), "the new tile is not above its soft limit");
            Check(ctrl == ctrl2, "no tile within 5 steps changed its controller");
        }
        // second pass: nothing left to shed
        foreach (var u in Mine(sim, a)) u.Path.Clear();
        FrontSystem.ShedOverfull(sim);
        Check(Mine(sim, a).All(u => u.Path.Count == 0), "a tile at its soft limit sheds nobody");

        // ---- 2. soft + 2: two go, lowest ids first, and not to the same place beyond its room
        foreach (var u in sim.State.Units.ToArray()) sim.DestroyUnit(u);
        sim.Tick();
        var g2 = Spawn(sim, a, T, soft + 2);
        foreach (var u in g2) u.Direction = 999;
        FrontSystem.ShedOverfull(sim);
        var ids2 = g2.Where(u => u.Path.Count > 0).Select(u => u.Id).OrderBy(i => i).ToList();
        var want2 = g2.OrderBy(u => u.Id).Take(2).Select(u => u.Id).ToList();
        Check(ids2.SequenceEqual(want2), "soft + 2 divisions: the two lowest ids are sent (" + string.Join(",", ids2) + ")");
        var ends = g2.Where(u => u.Path.Count > 0).GroupBy(u => u.Path[u.Path.Count - 1]).ToList();
        Check(ends.All(gr => gr.Count() <= sim.StackSoft(gr.Key)), "no destination gets more than its soft limit");

        // ---- 3. a division with a manual order (Pinned) is not moved; the next one in id order goes instead
        foreach (var u in sim.State.Units.ToArray()) sim.DestroyUnit(u);
        sim.Tick();
        var g3 = Spawn(sim, a, T, soft + 1);
        foreach (var u in g3) u.Direction = 999;
        var first = g3.OrderBy(u => u.Id).First(); first.Pinned = true;
        FrontSystem.ShedOverfull(sim);
        var mv3 = g3.Where(u => u.Path.Count > 0).ToList();
        Check(first.Path.Count == 0, "the pinned division stays");
        Check(mv3.Count == 1 && mv3[0].Id == g3.Where(u => !u.Pinned).Min(u => u.Id), "the lowest id among the others is sent instead");
        foreach (var u in g3) { u.Path.Clear(); u.Pinned = true; }
        FrontSystem.ShedOverfull(sim);
        Check(g3.All(u => u.Path.Count == 0), "all pinned: nobody moves");

        // ---- 4. training, retreating, in a battle: not moved
        foreach (var u in sim.State.Units.ToArray()) sim.DestroyUnit(u);
        sim.Tick();
        var g4 = Spawn(sim, a, T, soft + 1);
        foreach (var u in g4) u.Direction = 999;
        var ordered = g4.OrderBy(u => u.Id).ToList();
        ordered[0].TrainingDays = 20; ordered[1].Retreating = true; ordered[1].Path.Clear();
        FrontSystem.ShedOverfull(sim);
        var mv4 = g4.Where(u => u.Path.Count > 0).ToList();
        Check(ordered[0].Path.Count == 0 && ordered[1].Path.Count == 0, "a division in training and a retreating one are left alone");
        Check(mv4.Count == 1 && mv4[0].Id == ordered[2].Id, "the next eligible division goes instead");

        // ---- 5. nobody manages the country (human, no auto-cover) and the division is on no direction: it is not touched
        foreach (var u in sim.State.Units.ToArray()) sim.DestroyUnit(u);
        sim.Tick();
        var g5 = Spawn(sim, a, T, soft + 1);
        FrontSystem.ShedOverfull(sim);
        Check(g5.All(u => u.Path.Count == 0), "a human country without auto-cover keeps its unassigned divisions where they stand");
        st.Countries[a].AutoCover = true;
        FrontSystem.ShedOverfull(sim);
        Check(g5.Count(u => u.Path.Count > 0) == 1, "with auto-cover on the same stack is shed (" + g5.Count(u => u.Path.Count > 0) + " sent)");
        st.Countries[a].AutoCover = false;

        // ---- 6. no tile with room within range: the division stays
        foreach (var u in sim.State.Units.ToArray()) sim.DestroyUnit(u);
        sim.Tick();
        int saved = db.Rules.StackShedMaxSteps;
        db.Rules.StackShedMaxSteps = 1;
        try
        {
            foreach (int f in S.Free) Spawn(sim, a, f, sim.StackSoft(f));   // every own supplied neighbour is full up to its soft limit
            var g6 = Spawn(sim, a, T, soft + 1);
            foreach (var u in g6) u.Direction = 999;
            // other own supplied neighbours of T that were not in S.Free cannot exist (S.Free is all of them)
            FrontSystem.ShedOverfull(sim);
            Check(g6.All(u => u.Path.Count == 0), "every own supplied tile within 1 step is full: nobody is sent");
            db.Rules.StackShedMaxSteps = 0;
            foreach (var u in Mine(sim, a)) u.Path.Clear();
            FrontSystem.ShedOverfull(sim);
            Check(Mine(sim, a).All(u => u.Path.Count == 0), "stackShedMaxSteps 0 switches the rule off");
        }
        finally { db.Rules.StackShedMaxSteps = saved; }
        // a free tile exists but only beyond the range: with range 1 nothing moves, with the default range somebody goes
        foreach (var u in Mine(sim, a)) u.Path.Clear();
        FrontSystem.ShedOverfull(sim);
        var far = Mine(sim, a).Where(u => u.Path.Count > 0).ToList();
        Check(far.All(u => u.Path.Count <= saved && st.Tiles[u.Path[u.Path.Count - 1]].Controller == a && sim.Cache.IsSupplied(a, u.Path[u.Path.Count - 1])), "with the default range the overfull tile may use a tile 2+ steps away (" + far.Count + " sent)");

        // ---- 7. determinism: the same stage twice gives the same checksum after 80 days
        ulong h1 = Replay(db, sc, map), h2 = Replay(db, sc, map);
        Check(h1 != 0 && h1 == h2, "same stage, same shed decisions -> same checksum " + h1);
        return RunStalePaths(db, sc, map);
    }


    // ------------------------------------------------------------------ stale paths: an order blocked for more than stuckResetDays days is dropped (MovementSystem)
    static int RunStalePaths(Database db, ScenarioDef sc, MapData map)
    {
        Console.WriteLine("[stale paths: a blocked order is dropped after stuckResetDays]");
        int limit = db.Rules.StuckResetDays;
        Check(limit == 30, "rule loaded: stuckResetDays " + limit);
        Check(GameState.CurrentVersion >= 9, "save version is at least 9 (UnitState.StillDays)");
        var S = Fresh(db, sc, map);
        Check(S != null, "found a stage");
        if (S == null) return fails;
        var sim = S.L.Sim; var st = S.L.St; int a = S.L.A; int T = S.Tile; int N = S.Free[0];
        st.Countries[a].AutoCover = false;
        int hard = sim.StackHard(N);

        // ---- 1. next tile full to the hard cap with divisions that never leave: the order is dropped on day limit + 1, not before
        Spawn(sim, a, N, hard);
        var m = Spawn(sim, a, T, 1)[0];
        m.Path = new List<int> { N };
        Days(sim, limit);
        Check(m.Path.Count == 1 && m.StillDays == limit, "day " + limit + ": still waiting (" + m.StillDays + " blocked days)");
        Days(sim, 1);
        Check(m.Path.Count == 0 && m.StillDays == 0 && m.Tile == T, "day " + (limit + 1) + ": the order is dropped, the division stands (blocked days " + m.StillDays + ")");

        // ---- 2. a slow step is not a blocked one: with a very short limit the division still arrives
        foreach (var u in sim.State.Units.Where(x => x.Owner == a).ToArray()) sim.DestroyUnit(u);
        sim.Tick();
        int saved = db.Rules.StuckResetDays;
        db.Rules.StuckResetDays = 2;
        try
        {
            var w = Spawn(sim, a, T, 1)[0];
            w.Path = new List<int> { N };
            Days(sim, 40);
            Check(w.Tile == N && w.Path.Count == 0, "a division with free road arrives although the limit is 2 days (tile " + w.Tile + ")");
        }
        finally { db.Rules.StuckResetDays = saved; }

        // ---- 3. in training: the order waits, the counter does not run
        foreach (var u in sim.State.Units.Where(x => x.Owner == a).ToArray()) sim.DestroyUnit(u);
        sim.Tick();
        Spawn(sim, a, N, hard);
        var tr = Spawn(sim, a, T, 1)[0];
        tr.Path = new List<int> { N }; tr.TrainingDays = 100;
        Days(sim, limit + 10);
        Check(tr.Path.Count == 1 && tr.StillDays == 0, "a division in training keeps its order and counts no blocked days (" + tr.StillDays + ")");

        // ---- 4. save / load in the middle of the wait: the counter is saved, the reload resets on the same day
        foreach (var u in sim.State.Units.Where(x => x.Owner == a).ToArray()) sim.DestroyUnit(u);
        sim.Tick();
        Spawn(sim, a, N, hard);
        var b4 = Spawn(sim, a, T, 1)[0];
        b4.Path = new List<int> { N };
        Days(sim, 12);
        int id4 = b4.Id;
        var loaded = SaveSystem.FromJson(SaveSystem.ToJson(st)); var simL = new Simulation(db, loaded);
        var lb = loaded.Units.First(x => x.Id == id4);
        Check(lb.StillDays == b4.StillDays && lb.StillDays > 0, "the blocked-days counter survives a save (" + lb.StillDays + ")");
        Days(sim, limit - 12 + 1); for (int i = 0; i < limit - 12 + 1; i++) simL.Tick();
        Check(b4.Path.Count == 0 && lb.Path.Count == 0, "both the original and the reloaded game drop the order on the same day");
        Check(SaveSystem.Checksum(st) == SaveSystem.Checksum(loaded), "continuous game and reloaded game agree after the reset");
        bool rejected = false;
        try { SaveSystem.FromJson(SaveSystem.ToJson(st).Replace("\"Version\":" + GameState.CurrentVersion, "\"Version\":8")); } catch (SaveVersionException) { rejected = true; }
        Check(rejected, "a version 8 save is rejected with a clear error");
        return fails;
    }

    static ulong Replay(Database db, ScenarioDef sc, MapData map)
    {
        var S = Fresh(db, sc, map);
        if (S == null) return 0;
        var sim = S.L.Sim; int a = S.L.A;
        sim.State.Countries[a].AutoCover = true;
        int soft = sim.StackSoft(S.Tile);
        Spawn(sim, a, S.Tile, soft + 3);
        Spawn(sim, a, S.Free[0], sim.StackSoft(S.Free[0]));
        Days(sim, 80);
        return SaveSystem.Checksum(S.L.St);
    }
}
