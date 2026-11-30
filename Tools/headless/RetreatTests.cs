using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// Retreat mode (Retreat.cs): walking home through hostile tiles without capturing them, the start conditions, the anti-exploit rules, manual command errors,
// automatic retreat with AutoCover, save/load and determinism. Called from FoundationTest. Reuses the border layout of FrontRulesTests (both countries human).
public static class RetreatTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    static FrontRulesTests.Layout Fresh(Database db, ScenarioDef sc, MapData map)
    {
        var L = FrontRulesTests.Build(db, sc, map);
        if (L == null) return null;
        // nobody else on the stage: the scenario's own divisions would block tiles and start battles
        foreach (var u in L.St.Units.ToArray()) L.Sim.DestroyUnit(u);
        L.Sim.Tick();   // the supply picture exists only after the first day
        return L;
    }

    static List<int> Ids(params UnitState[] us) { return us.Select(u => u.Id).ToList(); }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[retreat mode]");
        var rl = db.Rules;
        var L = Fresh(db, sc, map);
        Check(L != null, "found a border for the retreat tests");
        if (L == null) return fails;
        var st = L.St; var sim = L.Sim; int a = L.A, b = L.B;
        int tpl = st.Countries[a].Templates[0].Id;
        Check(rl.RetreatOrgThreshold > 0 && rl.RetreatCutoffDays > 0 && rl.RetreatSiegeDays > 0 && rl.RetreatMaxSteps == 2 * rl.EnclaveRetreatSteps && rl.RetreatCooldownDays > 0,
            "rules loaded: threshold " + rl.RetreatOrgThreshold + ", cutoff " + rl.RetreatCutoffDays + " d, siege " + rl.RetreatSiegeDays + " d, max steps " + rl.RetreatMaxSteps + " (2 x enclaveRetreatSteps), cooldown " + rl.RetreatCooldownDays + " d");
        Check(GameState.CurrentVersion >= 5, "save version is at least 5 (retreat fields)");

        // ---- 1. org below the threshold, standing three tiles inside enemy land: walks home through two hostile tiles without capturing them
        var u1 = sim.SpawnUnit(a, tpl, L.T3); u1.Organization = 0;
        Check(!Retreat.IsHome(sim, u1) && Retreat.Need(sim, u1) == "org", "organization 0 on enemy ground: retreat needed (" + Retreat.Need(sim, u1) + ")");
        string err = sim.ExecuteNow(new RetreatCommand { CountryIndex = a, UnitIds = Ids(u1) });
        Check(err == null && u1.Retreating && u1.Path.Count > 0, "RetreatCommand accepted: path of " + u1.Path.Count + " steps (" + err + ")");
        int endTile = u1.Path[u1.Path.Count - 1];
        Check(st.Tiles[endTile].Controller == a && sim.Cache.InNetwork(a, endTile) && sim.Cache.IsSupplied(a, endTile) && sim.Graph.Distance(L.T3, endTile) <= rl.RetreatMaxSteps,
            "destination " + endTile + " is ours, in the network, supplied and within " + rl.RetreatMaxSteps + " steps");
        var visited = new HashSet<int>(); int changes = 0, battles = 0; long ctrlBefore = st.Tiles[L.TB].Controller + 1000L * st.Tiles[L.T2].Controller + 1000000L * st.Tiles[L.T3].Controller;
        for (int i = 0; i < 60 && (u1.Retreating || i == 0); i++)
        {
            sim.Tick();
            visited.Add(u1.Tile);
            changes += sim.Events.Count(e => e.Type == SimEventType.TileControllerChanged);
            battles += sim.Events.Count(e => e.Type == SimEventType.BattleStarted);
        }
        int hostilePassed = visited.Count(t => st.Tiles[t].Controller == b);
        Check(!u1.Retreating && st.Tiles[u1.Tile].Controller == a && Retreat.IsHome(sim, u1), "arrived on own supplied land (tile " + u1.Tile + "), retreat over");
        Check(hostilePassed >= 2, "it walked over " + hostilePassed + " hostile tiles on the way");
        Check(changes == 0 && st.Tiles[L.TB].Controller + 1000L * st.Tiles[L.T2].Controller + 1000000L * st.Tiles[L.T3].Controller == ctrlBefore, "no tile changed its controller (nothing captured)");
        Check(battles == 0 && u1.BattleId == 0, "no battle started");
        Check(u1.RetreatCooldown > 0 && u1.RetreatCooldown <= rl.RetreatCooldownDays, "cooldown runs after arriving (" + u1.RetreatCooldown + " days)");

        // ---- 2. it cannot use the retreat to advance
        err = sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = a, UnitIds = Ids(u1), TargetTile = L.TB });
        Check(err == "retreat_cooldown" && u1.Path.Count == 0, "right after the retreat an order onto hostile land is refused: " + err);
        u1.Path.Add(L.TB); u1.Pinned = true; int from = u1.Tile;
        sim.Tick();
        Check(u1.Path.Count == 0 && st.Tiles[L.TB].Controller == b, "even a forced order into hostile land is dropped during the cooldown (nothing captured)");
        err = sim.ExecuteNow(new RetreatCommand { CountryIndex = a, UnitIds = Ids(u1) });
        Check(err == "retreat_not_needed", "a division that is home cannot retreat (no teleport forward): " + err);
        var healthy = sim.SpawnUnit(a, tpl, L.T2);
        err = sim.ExecuteNow(new RetreatCommand { CountryIndex = a, UnitIds = Ids(healthy) });
        Check(err == "retreat_not_needed", "a healthy division on enemy ground that is not cut off for long cannot retreat: " + err);
        sim.DestroyUnit(healthy);
        for (int i = 0; i < rl.RetreatCooldownDays + 1; i++) sim.Tick();
        Check(u1.RetreatCooldown == 0, "cooldown over after " + rl.RetreatCooldownDays + " days");

        // ---- 3. a retreating division takes no other orders; it never attacks; an enemy division on the way means re-route or wait
        var u2 = sim.SpawnUnit(a, tpl, L.T3); u2.Organization = 0;
        err = sim.ExecuteNow(new RetreatCommand { CountryIndex = a, UnitIds = Ids(u2) });
        Check(err == null && u2.Retreating, "second division starts a retreat");
        err = sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = a, UnitIds = Ids(u2), TargetTile = L.T2 });
        Check(err == "retreating", "cannot be redirected to a hostile tile while retreating: " + err);
        err = sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = a, UnitIds = Ids(u2), TargetTile = L.TA });
        Check(err == "retreating", "no other order is accepted while retreating: " + err);
        int next = u2.Path[0];
        var guard = sim.SpawnUnit(b, st.Countries[b].Templates[0].Id, next);
        sim.Tick();
        Check(u2.BattleId == 0 && st.Battles.Count == 0, "an enemy division on its way does not start a battle: the retreating division never attacks");
        for (int i = 0; i < 5; i++) sim.Tick();
        Check(st.Battles.Count == 0 || st.Battles.All(bt => !bt.Attackers.Contains(u2.Id)), "still no attack after a few days");
        sim.DestroyUnit(guard); sim.DestroyUnit(u2);

        // ---- 4. command validation: error keys
        err = sim.ExecuteNow(new RetreatCommand { CountryIndex = a, UnitIds = new List<int>() });
        Check(err == "no_units", "no divisions: no_units (" + err + ")");
        var other = sim.SpawnUnit(b, st.Countries[b].Templates[0].Id, L.T3);
        err = sim.ExecuteNow(new RetreatCommand { CountryIndex = a, UnitIds = Ids(other) });
        Check(err == "no_units", "somebody else's division is ignored: " + err);
        sim.DestroyUnit(other);
        var u3 = sim.SpawnUnit(a, tpl, L.T3); u3.Organization = 0;
        int savedSteps = rl.RetreatMaxSteps; rl.RetreatMaxSteps = 1;
        err = sim.ExecuteNow(new RetreatCommand { CountryIndex = a, UnitIds = Ids(u3) });
        rl.RetreatMaxSteps = savedSteps;
        Check(err == "retreat_no_path" && !u3.Retreating, "needed but no supplied land within reach: retreat_no_path (" + err + ")");
        var calm = sim.SpawnUnit(a, tpl, L.TA);
        err = sim.ExecuteNow(new RetreatCommand { CountryIndex = a, UnitIds = Ids(calm, u3) });
        Check(err == null && u3.Retreating && !calm.Retreating, "mixed selection: the division that needs it retreats, the other is left alone");
        sim.DestroyUnit(calm); sim.DestroyUnit(u3);
        // threshold boundary: just above stays, just below goes
        var u4 = sim.SpawnUnit(a, tpl, L.T3); long maxOrg = Divisions.StatsOf(sim, u4).MaxOrganization;
        u4.Organization = Fx.Mul(maxOrg, Fx.FromDouble(rl.RetreatOrgThreshold)) + 1;
        Check(Retreat.Need(sim, u4) == null, "organization just above the threshold: no retreat");
        u4.Organization = Fx.Mul(maxOrg, Fx.FromDouble(rl.RetreatOrgThreshold)) - 1;
        Check(Retreat.Need(sim, u4) == "org", "organization just below the threshold: retreat");
        sim.DestroyUnit(u4);

        // ---- 5. cut off for more than retreatCutoffDays: a group bigger than enclaveMaxTiles (the enclave rule does not cover it), not a single-tile pocket
        var Lc = Fresh(db, sc, map);
        var stc = Lc.St; var simc = Lc.Sim; int ac = Lc.A;
        var group = new List<int> { Lc.Q };
        foreach (int nb in Nb(simc, Lc.Q)) { if (group.Count > Lc.Sim.Db.Rules.EnclaveMaxTiles) break; if (stc.Tiles[nb].Controller == Lc.B && FrontRulesTests.Land(simc, nb)) group.Add(nb); }
        foreach (int t in group) simc.SetController(t, ac);
        var cut = simc.SpawnUnit(ac, stc.Countries[ac].Templates[0].Id, Lc.Q);
        var pocket = group.Count <= rl.EnclaveMaxTiles;
        int need = -1;
        for (int day = 1; day <= rl.RetreatCutoffDays + 2; day++)
        {
            simc.Tick();
            if (need < 0 && Retreat.Need(simc, cut) == "cutoff") need = day;
        }
        Check(!pocket && !simc.Cache.InNetwork(ac, Lc.Q), "cut-off group of " + group.Count + " tiles (bigger than enclaveMaxTiles " + rl.EnclaveMaxTiles + ")");
        Check(need == rl.RetreatCutoffDays + 1, "a healthy division becomes retreat-eligible on day " + need + " (retreatCutoffDays " + rl.RetreatCutoffDays + " + 1)");
        // a single-tile pocket is decided by the enclave rule, not by retreat
        var Lp = Fresh(db, sc, map);
        Lp.Sim.SetController(Lp.Q, Lp.A);
        var lone = Lp.Sim.SpawnUnit(Lp.A, Lp.St.Countries[Lp.A].Templates[0].Id, Lp.Q);
        for (int day = 1; day < rl.EnclaveCollapseDays; day++) Lp.Sim.Tick();
        Check(Retreat.Need(Lp.Sim, lone) == null && lone.StrandedDays == 0, "a one-tile pocket (enclave timer running) is left to the enclave rule: no retreat on day " + (rl.EnclaveCollapseDays - 1));

        // ---- 6. closed big-city region for more than retreatSiegeDays; the siege order itself is exempt
        var Ls = Fresh(db, sc, map);
        var sts = Ls.St; var sims = Ls.Sim; int bs = Ls.B;
        RegionState city = null; int oblast = -1;
        foreach (var r in sts.Regions)
        {
            if (!r.BigCity || r.Owner != bs || r.CityTile < 0 || sts.Tiles[r.CityTile].Controller != bs) continue;
            foreach (int t in r.Tiles) if (t != r.CityTile && sts.Tiles[t].Controller == bs && FrontRulesTests.Land(sims, t)) { oblast = t; break; }
            if (oblast >= 0) { city = r; break; }
        }
        Check(city != null, "found a big city of B with an oblast tile");
        if (city != null)
        {
            var sieger = sims.SpawnUnit(Ls.A, sts.Countries[Ls.A].Templates[0].Id, oblast);
            var besieger = sims.SpawnUnit(Ls.A, sts.Countries[Ls.A].Templates[0].Id, oblast);
            int needDay = -1;
            for (int day = 1; day <= rl.RetreatSiegeDays + 2; day++)
            {
                sims.Tick();
                if (needDay < 0 && sieger.ClosedRegionDays > rl.RetreatSiegeDays) needDay = day;
                if (day == rl.RetreatSiegeDays + 1) { besieger.Path.Clear(); besieger.Path.Add(city.CityTile); }   // ordered onto the city hex = part of the siege
            }
            Check(sieger.ClosedRegionDays == rl.RetreatSiegeDays + 2 || needDay == rl.RetreatSiegeDays + 1, "closed-region days count up (" + sieger.ClosedRegionDays + ")");
            Check(Retreat.Need(sims, sieger) == "siege", "idle division in the closed region: siege retreat after " + rl.RetreatSiegeDays + " days (" + Retreat.Need(sims, sieger) + ")");
            Check(Retreat.Need(sims, besieger) == null, "a division ordered onto the city hex is part of the siege: no retreat");
        }

        // ---- 7. AutoCover starts the retreat by itself, a human without it does not
        var La = Fresh(db, sc, map);
        var ua = La.Sim.SpawnUnit(La.A, La.St.Countries[La.A].Templates[0].Id, La.T3); ua.Organization = 0;
        for (int i = 0; i < 3; i++) La.Sim.Tick();
        Check(!ua.Retreating && ua.Path.Count == 0 && La.St.Tiles[ua.Tile].Controller == La.B, "AutoCover off: the human division stays where it is");
        La.St.Countries[La.A].AutoCover = true;
        La.Sim.Tick();
        Check(ua.Retreating || ua.Tile != La.T3, "AutoCover on: the same division starts to retreat by itself");
        for (int i = 0; i < 40 && ua.Retreating; i++) La.Sim.Tick();
        Check(!ua.Retreating && La.St.Tiles[ua.Tile].Controller == La.A && La.St.Tiles[La.T3].Controller == La.B, "it got home without capturing anything");

        // ---- 8. save/load in the middle of a retreat, determinism
        Func<FrontRulesTests.Layout> setup = () =>
        {
            var Lx = Fresh(db, sc, map); var ux = Lx.Sim.SpawnUnit(Lx.A, Lx.St.Countries[Lx.A].Templates[0].Id, Lx.T3); ux.Organization = 0;
            Lx.Sim.ExecuteNow(new RetreatCommand { CountryIndex = Lx.A, UnitIds = new List<int> { ux.Id } });
            return Lx;
        };
        var L1 = setup(); var L2 = setup();
        for (int i = 0; i < 2; i++) { L1.Sim.Tick(); L2.Sim.Tick(); }
        var mid = L1.St.Units.First(x => x.Retreating);
        Check(mid.Retreating && mid.Path.Count > 0, "still on the way after 2 days");
        var loaded = SaveSystem.FromJson(SaveSystem.ToJson(L1.St)); var simL = new Simulation(db, loaded);
        Check(loaded.Units.Any(x => x.Retreating && x.Path.Count == mid.Path.Count), "the retreat is part of the save");
        for (int i = 0; i < 25; i++) { L1.Sim.Tick(); L2.Sim.Tick(); simL.Tick(); }
        Check(SaveSystem.Checksum(L1.St) == SaveSystem.Checksum(L2.St), "two identical games with a retreat give the same checksum");
        Check(SaveSystem.Checksum(L1.St) == SaveSystem.Checksum(loaded), "save/load mid-retreat continues identically (cooldown, counters, arrival)");
        var done = L1.St.Units.First();
        Check(!done.Retreating && done.RetreatCooldown >= 0 && L1.St.Tiles[done.Tile].Controller == L1.A, "the saved game finished the retreat on own land");
        return fails;
    }

    static IEnumerable<int> Nb(Simulation s, int t) { for (int d = 0; d < TileGraph.MaxDegree; d++) { int n = s.Graph.Neighbor(t, d); if (n >= 0) yield return n; } }
}
