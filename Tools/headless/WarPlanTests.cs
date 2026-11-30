using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// AI concentration plan (WarPlan.cs): the plan target is picked and expires, divisions walk to the border of the target in small steps over own land only,
// the other borders keep their garrison, stack limits and supply are respected, the evaluation turns Ok and the AI then declares and drops the plan,
// the plan survives save/load and the whole thing is deterministic. Called from FoundationTest. Test code stays mcs-compatible (no FirstOrDefault(pred, default),
// no lambda parameter that shadows an outer local).
public static class WarPlanTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    static WarEvaluation Eval(Simulation sim, int a, int b) { return WarEvaluation.Evaluate(new WarEvaluation.Context(sim, a, WarEvaluation.OwnerAdjacency(sim)), b); }

    sealed class World { public Simulation Sim; public GameState St; public int A, B; public List<int> Others = new List<int>(); public int[] InitialCover; }

    /// <summary>A fresh all-human game where country A has divisions standing in its capital region (spread over distinct tiles, none near any border) and every
    /// condition of the war evaluation on B holds except the army layout: the plan candidate.</summary>
    static World Build(Database db, ScenarioDef sc, MapData map)
    {
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        foreach (var c in st.Countries) c.IsAI = false;
        foreach (var u in st.Units.ToArray()) sim.DestroyUnit(u);
        st.Alliances.Clear();
        sim.Tick();
        int n = st.Countries.Count; var adj = WarEvaluation.OwnerAdjacency(sim);
        for (int a = 0; a < n; a++)
        {
            var ca = st.Countries[a];
            if (!ca.Alive || ca.Minor || ca.CannotDeclareWar || ca.CapitalRegion < 0) continue;
            var cx = new WarEvaluation.Context(sim, a, adj);
            var others = new List<int>(); for (int o = 0; o < n; o++) if (o != a && cx.BorderTiles[o] != null && st.Countries[o].Alive) others.Add(o);
            if (others.Count < 2) continue;                     // want at least one "other" border so the garrison rule is exercised
            for (int bi = 0; bi < others.Count; bi++)
            {
                int b = others[bi];
                // divisions: (target army - 1) free ones on distinct tiles of the capital region (no border tile), and two at every other border (garrison + one surplus)
                var cap = st.Regions[ca.CapitalRegion];
                int free = sim.Db.Rules.AiWarMinDivisions - 1;
                var spawned = new List<UnitState>(); int tpl = ca.Templates[0].Id; bool laidOut = free <= cap.Tiles.Count;
                for (int i = 0; i < free && i < cap.Tiles.Count; i++) spawned.Add(sim.SpawnUnit(a, tpl, cap.Tiles[i]));
                var nearB = cx.Near(b);
                foreach (int o in others)
                {
                    if (o == b) continue;
                    var nearO = cx.Near(o); var tiles = new List<int>();
                    for (int t = 0; t < st.Tiles.Length && tiles.Count < 2; t++)
                        if (nearO[t] && !nearB[t] && st.Tiles[t].Owner == a && st.Tiles[t].Controller == a && sim.Cache.IsSupplied(a, t) && IsBorderTile(sim, a, t)) tiles.Add(t);
                    if (tiles.Count == 0) { laidOut = false; break; }   // (a division off a supplied border tile would be moved by the ordinary peacetime spreading)
                    spawned.Add(sim.SpawnUnit(a, tpl, tiles[0])); spawned.Add(sim.SpawnUnit(a, tpl, tiles[tiles.Count - 1]));
                }
                ca.Money = 1000000 * Fx.One; ca.Manpower = 10000000; ca.MoneyRate = 10 * Fx.One; ca.PoliticalPower = 500 * Fx.One;
                sim.Tick();
                var ev = Eval(sim, a, b);
                if (laidOut && ev.PlanCandidate && !ev.Ok)
                {
                    var w = new World { Sim = sim, St = st, A = a, B = b };
                    foreach (int o in others) if (o != b) w.Others.Add(o);
                    return w;
                }
                foreach (var u in spawned) sim.DestroyUnit(u);
            }
        }
        return null;
    }

    static bool IsBorderTile(Simulation sim, int a, int tile)
    {
        for (int d = 0; d < TileGraph.MaxDegree; d++)
        {
            int nb = sim.Graph.Neighbor(tile, d); if (nb < 0) continue;
            int ctrl = sim.State.Tiles[nb].Controller;
            if (ctrl >= 0 && ctrl != a) return true;
        }
        return false;
    }

    static int Cover(Simulation sim, int a, int o)
    {
        var cx = new WarEvaluation.Context(sim, a, WarEvaluation.OwnerAdjacency(sim)); var near = cx.Near(o); int k = 0;
        foreach (var u in sim.State.Units) if (u.Owner == a && near[u.Tile]) k++;
        return k;
    }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[AI concentration plan]");
        var rl = db.Rules;
        Check(rl.AiPlanGarrison >= 0 && rl.AiPlanMovesPerThink >= 1 && rl.AiPlanMaxDays >= 1 && rl.AiPlanWalkSteps >= 1, "rules loaded: garrison " + rl.AiPlanGarrison + ", moves/think " + rl.AiPlanMovesPerThink + ", max " + rl.AiPlanMaxDays + " d, cooldown " + rl.AiPlanCooldownDays + " d");

        var W = Build(db, sc, map);
        Check(W != null, "found a plan candidate layout (all conditions but the army layout hold)");
        if (W == null) return fails;
        var sim = W.Sim; var st = W.St; int a = W.A, b = W.B; var ca = st.Countries[a];
        Console.WriteLine("  (country " + ca.Tag + " against " + st.Countries[b].Tag + ", other borders: " + string.Join(",", W.Others.Select(o => st.Countries[o].Tag)) + ")");

        // ---- picking, keeping and expiring the plan
        var ev0 = Eval(sim, a, b);
        Check(ev0.PlanCandidate && !ev0.Ok && (ev0.Fail == "no_ready_army" || ev0.Fail.StartsWith("other_border_uncovered")), "the evaluation fails only on the army layout: " + ev0.Fail);
        WarPlan.Update(sim, ca, new List<WarEvaluation> { ev0 });
        Check(ca.WarPlanTarget == b && ca.WarPlanSinceTick == st.Tick, "the plan target is the plan candidate");
        WarPlan.Update(sim, ca, new List<WarEvaluation>());
        Check(ca.WarPlanTarget == -1, "a target that is not a candidate any more drops the plan");
        WarPlan.Update(sim, ca, new List<WarEvaluation> { ev0 });
        st.Tick += rl.AiPlanMaxDays + 1;
        WarPlan.Update(sim, ca, new List<WarEvaluation> { ev0 });
        Check(ca.WarPlanTarget == -1 && ca.WarPlanBlockedUntil == st.Tick + rl.AiPlanCooldownDays, "a plan older than aiPlanMaxDays expires and blocks planning for the cooldown");
        WarPlan.Update(sim, ca, new List<WarEvaluation> { ev0 });
        Check(ca.WarPlanTarget == -1, "no new plan during the cooldown");
        st.Tick -= rl.AiPlanMaxDays + 1; ca.WarPlanBlockedUntil = 0;
        WarPlan.Update(sim, ca, new List<WarEvaluation> { ev0 });
        Check(ca.WarPlanTarget == b, "plan set again");

        // ---- the walk: weekly steps, own land only, supplied destinations with room, garrison kept
        var cover0 = new Dictionary<int, int>(); foreach (int o in W.Others) cover0[o] = Cover(sim, a, o);
        int garrison = Math.Max(rl.AiPlanGarrison, rl.AiOtherBorderCover);
        int maxStep = 0, foreignDays = 0, garrisonBreaks = 0, badPaths = 0, badDest = 0, weeks = 0; bool ok = false; int okDay = -1;
        for (int day = 0; day < 365 && !ok; day++)
        {
            if (day % 7 == 0)
            {
                weeks++;
                var before = new Dictionary<int, List<int>>(); foreach (var u in st.Units) if (u.Owner == a) before[u.Id] = new List<int>(u.Path);
                WarPlan.Prepare(sim, ca);
                WarPlan.Concentrate(sim, ca);
                int started = 0;
                foreach (var u in st.Units)
                {
                    if (u.Owner != a || u.Path.Count == 0 || before[u.Id].Count > 0) continue;
                    started++;
                    foreach (int t in u.Path) if (st.Tiles[t].Controller != a) badPaths++;
                    int end = u.Path[u.Path.Count - 1];
                    if (!sim.Cache.IsSupplied(a, end)) badDest++;
                }
                if (started > maxStep) maxStep = started;
                foreach (int o in W.Others) if (Cover(sim, a, o) < Math.Min(cover0[o], garrison)) garrisonBreaks++;   // cover counted at the moment of the order (paths still ahead)
            }
            sim.Tick();
            foreach (var u in st.Units) if (u.Owner == a && st.Tiles[u.Tile].Controller != a) foreignDays++;
            if (day % 7 == 6) { var e = Eval(sim, a, b); if (e.Ok) { ok = true; okDay = day + 1; } }
        }
        Check(maxStep <= rl.AiPlanMovesPerThink && maxStep > 0, "at most aiPlanMovesPerThink (" + rl.AiPlanMovesPerThink + ") divisions start walking per think (" + maxStep + ")");
        Check(badPaths == 0, "every walk goes over own-controlled tiles only (" + badPaths + " foreign tiles on paths)");
        Check(foreignDays == 0, "no division of the plan owner stands on a tile it does not control in peace (" + foreignDays + " division-days)");
        Check(badDest == 0, "every walk ends on a supplied tile (" + badDest + " unsupplied)");
        Check(garrisonBreaks == 0, "every other border keeps at least min(its cover, " + garrison + ") divisions (" + garrisonBreaks + " breaks)");
        Check(ok, "the war evaluation turns OK after the divisions arrived (day " + okDay + ")");
        if (ok)
        {
            var e = Eval(sim, a, b);
            Check(e.ReadyNear >= rl.AiWarMinDivisions, "ready divisions at the target border: " + e.ReadyNear + " of " + rl.AiWarMinDivisions);
            foreach (int o in W.Others) Check(Cover(sim, a, o) >= rl.AiOtherBorderCover, "border with " + st.Countries[o].Tag + " is still covered (" + Cover(sim, a, o) + ")");
            // stack limits: no tile near the target border holds more than its soft limit because of the plan
            var cx = new WarEvaluation.Context(sim, a, WarEvaluation.OwnerAdjacency(sim)); var near = cx.Near(b); int over = 0;
            for (int t = 0; t < st.Tiles.Length; t++) if (near[t] && sim.Cache.UnitsAt(t).Count > sim.StackSoft(t)) over++;
            Check(over == 0, "no tile of the staging zone is above its soft stack limit (" + over + ")");

            // ---- the AI declares (the real think) and drops the plan
            ca.IsAI = true;
            for (int day = 0; day < 31 && st.Wars.Count == 0; day++) sim.Tick();
            bool declared = st.Wars.Count == 1 && st.Wars[0].Declarer == a && st.Wars[0].Target == b;
            Check(declared && ca.WarPlanTarget == -1, "the AI declares the war on the plan target and the plan is dropped (war " + (st.Wars.Count > 0 ? st.Countries[st.Wars[0].Declarer].Tag + "->" + st.Countries[st.Wars[0].Target].Tag : "none") + ")");
            Check(st.Wars.Count == 0 || st.Wars[0].Goals.Count > 0, "the war has a recorded goal");
        }

        // ---- save/load and determinism
        {
            var W2 = Build(db, sc, map); var sim2 = W2.Sim; var st2 = W2.St; var c2 = st2.Countries[W2.A];
            WarPlan.Update(sim2, c2, new List<WarEvaluation> { Eval(sim2, W2.A, W2.B) });
            for (int day = 0; day < 40; day++) { if (day % 7 == 0) { WarPlan.Prepare(sim2, c2); WarPlan.Concentrate(sim2, c2); } sim2.Tick(); }
            c2.WarPlanBlockedUntil = 123;
            var loaded = SaveSystem.FromJson(SaveSystem.ToJson(st2)); var simL = new Simulation(db, loaded);
            var cl = loaded.Countries[W2.A];
            Check(cl.WarPlanTarget == c2.WarPlanTarget && cl.WarPlanSinceTick == c2.WarPlanSinceTick && cl.WarPlanBlockedUntil == 123 && loaded.Version == GameState.CurrentVersion,
                "the plan (target, start tick, blocked-until) is part of the save, version " + loaded.Version);
            // (the supply picture of a loaded game exists after its first tick, so the AI think - which runs inside a tick - is called after it, as in the game)
            for (int day = 0; day < 30; day++) { sim2.Tick(); simL.Tick(); if (day % 7 == 0) { WarPlan.Prepare(sim2, c2); WarPlan.Concentrate(sim2, c2); WarPlan.Prepare(simL, cl); WarPlan.Concentrate(simL, cl); } }
            Check(SaveSystem.Checksum(st2) == SaveSystem.Checksum(loaded), "the loaded game and the original stay identical while the plan runs");

            var W3 = Build(db, sc, map); var c3 = W3.St.Countries[W3.A];
            WarPlan.Update(W3.Sim, c3, new List<WarEvaluation> { Eval(W3.Sim, W3.A, W3.B) });
            for (int day = 0; day < 70; day++) { if (day % 7 == 0) { WarPlan.Prepare(W3.Sim, c3); WarPlan.Concentrate(W3.Sim, c3); } W3.Sim.Tick(); }
            var W4 = Build(db, sc, map); var c4 = W4.St.Countries[W4.A];
            WarPlan.Update(W4.Sim, c4, new List<WarEvaluation> { Eval(W4.Sim, W4.A, W4.B) });
            for (int day = 0; day < 70; day++) { if (day % 7 == 0) { WarPlan.Prepare(W4.Sim, c4); WarPlan.Concentrate(W4.Sim, c4); } W4.Sim.Tick(); }
            Check(SaveSystem.Checksum(W3.St) == SaveSystem.Checksum(W4.St), "two runs of the same plan give the same checksum");
        }

        // ---- a country without a plan is left alone
        {
            var W5 = Build(db, sc, map); var c5 = W5.St.Countries[W5.A];
            var before = SaveSystem.Checksum(W5.St);
            Check(WarPlan.Concentrate(W5.Sim, c5) == null && !WarPlan.Prepare(W5.Sim, c5) && SaveSystem.Checksum(W5.St) == before, "no plan: Concentrate and Prepare do nothing");
        }
        return fails;
    }
}
