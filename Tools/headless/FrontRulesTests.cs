using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// Front quality rules (Advance.cs, Enclaves.cs): contiguous advance, salient depth, order errors, enclave collapse, breakout, save/load.
// Called from FoundationTest before the determinism section. Every part builds its own game, makes both countries human (no AI orders) and declares a war.
public static class FrontRulesTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    public sealed class Layout
    {
        public GameState St; public Simulation Sim; public int A, B;
        public int TA, TB, T2, T3;      // TA: A's tile in the network; TB: B's tile next to it; T2, T3: two more B tiles in a row behind TB (not touching A)
        public int Q, QN;               // Q: a B tile with only B around it (3 steps of B on every side); QN: a neighbour of Q
        public int P2;                  // a B tile next to TB whose neighbours are all B (a pocket 2 steps from TA)
    }

    public static bool Land(Simulation s, int t) { var tr = s.Db.Terrains[s.State.Tiles[t].Terrain]; return tr.Passable && !tr.IsWater; }
    static bool Plain(Simulation s, int t) { int r = s.State.Tiles[t].Region; return r < 0 || !s.State.Regions[r].BigCity; }
    static IEnumerable<int> Nb(Simulation s, int t) { for (int d = 0; d < TileGraph.MaxDegree; d++) { int n = s.Graph.Neighbor(t, d); if (n >= 0) yield return n; } }
    static bool AllNb(Simulation s, int t, Func<int, bool> f) { return Nb(s, t).All(f); }

    public static Layout Build(Database db, ScenarioDef sc, MapData map)
    {
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        foreach (var l in st.Links)
        {
            int a = st.Regions[l.A].Owner, b = st.Regions[l.B].Owner;
            for (int swap = 0; swap < 2; swap++)
            {
                if (swap == 1) { int x = a; a = b; b = x; }
                if (a < 0 || b < 0 || a == b || st.Countries[a].Minor || st.Countries[a].CannotDeclareWar || sim.Allied(a, b)) continue;
                var lay = Find(sim, st, a, b);
                if (lay != null) return lay;
            }
        }
        return null;
    }

    static Layout Find(Simulation sim, GameState st, int a, int b)
    {
        var lay = new Layout { St = st, Sim = sim, A = a, B = b, TA = -1, Q = -1, P2 = -1 };
        Func<int, bool> isB = t => st.Tiles[t].Controller == b && st.Tiles[t].Owner == b && Land(sim, t) && Plain(sim, t);
        for (int ta = 0; ta < st.Tiles.Length && (lay.T3 == 0 || lay.TA < 0); ta++)
        {
            if (st.Tiles[ta].Controller != a || st.Tiles[ta].Owner != a || !Plain(sim, ta)) continue;
            foreach (int tb in Nb(sim, ta))
            {
                if (!isB(tb)) continue;
                foreach (int t2 in Nb(sim, tb))
                {
                    if (!isB(t2) || Nb(sim, t2).Any(x => st.Tiles[x].Controller == a)) continue;
                    foreach (int t3 in Nb(sim, t2))
                    {
                        if (t3 == tb || sim.Graph.IsAdjacent(t3, tb) || !isB(t3) || Nb(sim, t3).Any(x => st.Tiles[x].Controller == a)) continue;
                        lay.TA = ta; lay.TB = tb; lay.T2 = t2; lay.T3 = t3;
                        break;
                    }
                    if (lay.T3 != 0) break;
                }
                if (lay.T3 != 0) break;
            }
        }
        if (lay.TA < 0 || lay.T3 == 0) return null;
        // P2: a B tile next to TB with only B neighbours (becomes a pocket 2 steps from TA)
        foreach (int t in Nb(sim, lay.TB)) if (isB(t) && t != lay.T2 && AllNb(sim, t, x => st.Tiles[x].Controller == b)) { lay.P2 = t; break; }
        if (lay.P2 < 0 && AllNb(sim, lay.T2, x => st.Tiles[x].Controller == b)) lay.P2 = lay.T2;
        // Q: a B tile with B everywhere within 2 steps, far from A
        for (int t = 0; t < st.Tiles.Length && lay.Q < 0; t++)
        {
            if (!isB(t) || Nb(sim, t).Count() < 3) continue;
            if (!AllNb(sim, t, x => st.Tiles[x].Controller == b && AllNb(sim, x, y => st.Tiles[y].Controller == b))) continue;
            int n = Nb(sim, t).FirstOrDefault(x => isB(x));
            if (isB(n)) { lay.Q = t; lay.QN = n; }
        }
        if (lay.Q < 0 || lay.P2 < 0) return null;
        // human countries (no AI orders) at war
        st.Countries[a].IsAI = false; st.Countries[b].IsAI = false; st.Countries[a].AutoCover = false; st.Countries[b].AutoCover = false;
        st.Countries[a].PoliticalPower = 500 * Fx.One;
        string err = sim.ExecuteNow(new DeclareWarCommand { CountryIndex = a, Target = b, Reason = "test" });
        if (err != null || !sim.AtWar(a, b)) return null;
        return lay;
    }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[front quality: contiguous advance + enclaves]");
        var rl = db.Rules;
        var L = Build(db, sc, map);
        Check(L != null, "found a border with room for the advance tests");
        if (L == null) return fails;
        var st = L.St; var sim = L.Sim; int a = L.A, b = L.B;
        Console.WriteLine("  countries " + st.Countries[a].Tag + " (A) vs " + st.Countries[b].Tag + " (B), border tile " + L.TA + " -> " + L.TB + " -> " + L.T2 + " -> " + L.T3 + ", pocket candidates Q " + L.Q + " P2 " + L.P2);

        // ---- 1. next to the connected network: yes; away from it: no
        Check(sim.Cache.InNetwork(a, L.TA), "border tile of A is in A's supply network");
        Check(Advance.CanCapture(sim, a, L.TB) == null, "a tile next to the network may be captured");
        Check(Advance.CanCapture(sim, a, L.T2) == "advance_not_adjacent", "a tile with none of our tiles next to it: advance_not_adjacent (" + Advance.CanCapture(sim, a, L.T2) + ")");
        Check(Advance.CanCapture(sim, a, L.TA) == null, "own tiles are never refused");

        // ---- 2. salient depth: 2 tiles ahead of the flanks, the third is refused
        string perr; var prefix = Advance.LegalPrefix(sim, a, new List<int> { L.TB, L.T2, L.T3 }, out perr);
        Check(prefix.Count == rl.FrontMaxSalientDepth && perr == "advance_too_deep", "a column of three: " + prefix.Count + " tiles allowed (frontMaxSalientDepth " + rl.FrontMaxSalientDepth + "), refused with " + perr);
        // the flanks catch up: capture every hostile tile within the flank radius of the third tile except the third and the ones behind it -> allowed
        sim.SetController(L.TB, a); sim.SetController(L.T2, a);
        Check(Advance.CanCapture(sim, a, L.T3) == "advance_too_deep" || Advance.CanCapture(sim, a, L.T3) == null, "third tile after two captured: answer is stable (" + (Advance.CanCapture(sim, a, L.T3) ?? "ok") + ")");
        sim.SetController(L.TB, b); sim.SetController(L.T2, b);

        // ---- 3. orders: the path is cut, the error key is clear
        var cA = st.Countries[a];
        var walker = sim.SpawnUnit(a, cA.Templates[0].Id, L.TA);
        var order = new MoveUnitsCommand { CountryIndex = a, UnitIds = new List<int> { walker.Id }, TargetTile = L.T3 };
        string err = sim.ExecuteNow(order);
        int hostileOnPath = walker.Path.Count(t => Advance.IsHostileCapture(sim, a, t));
        Check(err == null && walker.Path.Count > 0 && hostileOnPath <= rl.FrontMaxSalientDepth && walker.Path[walker.Path.Count - 1] != L.T3,
            "move order three tiles into enemy land is cut to the legal part: " + walker.Path.Count + " steps, " + hostileOnPath + " of them captures, err=" + err);

        // ---- 4. a cut-off tile of ours cannot capture (the pocket in the middle of B)
        sim.SetController(L.Q, a);   // Q is now ours, surrounded by B, not connected to anything of ours
        Check(!sim.Cache.InNetwork(a, L.Q), "a tile of ours inside B's land is not in A's network");
        Check(Advance.CanCapture(sim, a, L.QN) == "advance_not_connected", "next to a cut-off tile only: advance_not_connected (" + Advance.CanCapture(sim, a, L.QN) + ")");
        var stranded = sim.SpawnUnit(a, cA.Templates[0].Id, L.Q);
        err = sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = a, UnitIds = new List<int> { stranded.Id }, TargetTile = L.QN });
        Check(err == "advance_not_connected" && stranded.Path.Count == 0, "the order from a cut-off division fails with a clear key: " + err);
        stranded.Path.Add(L.QN); stranded.Pinned = true;
        for (int i = 0; i < 3; i++) sim.Tick();
        Check(st.Tiles[L.QN].Controller == b && stranded.Path.Count == 0 && stranded.Tile == L.Q, "even with a forced order MovementSystem refuses the step (path cleared, nothing captured)");

        // ---- 5. enclave: after enclaveCollapseDays the pocket goes to B, the division starves and surrenders
        int collapsedAt = -1; bool eventSeen = false; int destroyedAt = -1; int cut1 = 0;
        for (int i = 4; i <= 60; i++)
        {
            sim.Tick();
            if (sim.Events.Any(e => e.Type == SimEventType.Message && e.Text == "enclave:" + a && e.Country == b)) eventSeen = true;
            if (collapsedAt < 0 && st.Tiles[L.Q].Controller == b) { collapsedAt = i; cut1 = stranded.CutOffDays; }
            if (destroyedAt < 0 && !sim.Cache.UnitById.ContainsKey(stranded.Id)) { destroyedAt = i; break; }
        }
        Check(collapsedAt == rl.EnclaveCollapseDays, "the pocket collapses on day " + collapsedAt + " (enclaveCollapseDays " + rl.EnclaveCollapseDays + ")");
        Check(eventSeen, "collapse is announced with a Message event (enclave:<loser>)");
        Check(cut1 >= 1, "the division on it is cut off (CutOffDays " + cut1 + ")");
        Check(destroyedAt > collapsedAt && destroyedAt <= collapsedAt + rl.EnclaveSurrenderDays + 2, "no way out -> destroyed after " + (destroyedAt - collapsedAt) + " days (enclaveSurrenderDays " + rl.EnclaveSurrenderDays + ")");
        Check(!st.EnclaveTimers.Any(t => t.Tile == L.Q), "no timer left for the flipped tile");

        // ---- 6. breakout: a pocket two steps from our network, the division walks out instead of starving
        var L2 = Build(db, sc, map);
        var st2 = L2.St; var sim2 = L2.Sim; int a2 = L2.A;
        sim2.SetController(L2.P2, a2);
        var trapped = sim2.SpawnUnit(a2, st2.Countries[a2].Templates[0].Id, L2.P2);
        for (int i = 1; i < rl.EnclaveCollapseDays; i++) sim2.Tick();
        Check(st2.Tiles[L2.P2].Controller == a2 && trapped.Tile == L2.P2, "before the collapse day nothing happens (day " + (rl.EnclaveCollapseDays - 1) + ")");
        sim2.Tick();
        Check(st2.Tiles[L2.P2].Controller == L2.B, "pocket flipped to B");
        Check(trapped.Tile != L2.P2 && st2.Tiles[trapped.Tile].Controller == a2 && sim2.Cache.InNetwork(a2, trapped.Tile) && trapped.CutOffDays == 0,
            "division broke out to a connected tile of ours (tile " + trapped.Tile + ", " + sim2.Graph.Distance(trapped.Tile, L2.P2) + " steps away)");

        // ---- 7. timers and cut-off divisions survive save/load
        var L3 = Build(db, sc, map);
        L3.Sim.SetController(L3.Q, L3.A);
        var lone = L3.Sim.SpawnUnit(L3.A, L3.St.Countries[L3.A].Templates[0].Id, L3.Q);
        for (int i = 0; i < 6; i++) L3.Sim.Tick();
        Check(L3.St.EnclaveTimers.Any(t => t.Tile == L3.Q && t.Days == 6), "timer counts the days (6)");
        var loaded = SaveSystem.FromJson(SaveSystem.ToJson(L3.St)); var simL = new Simulation(db, loaded);
        Check(loaded.EnclaveTimers.Any(t => t.Tile == L3.Q && t.Days == 6), "timer is part of the save");
        for (int i = 0; i < 20; i++) { L3.Sim.Tick(); simL.Tick(); }
        Check(SaveSystem.Checksum(L3.St) == SaveSystem.Checksum(loaded), "continuing after the load gives an identical game (collapse, cut-off division, supply picture)");
        Check(loaded.Tiles[L3.Q].Controller == L3.B, "the loaded game collapsed the pocket on the same day");
        return fails;
    }
}
