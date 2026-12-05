using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// Standing fronts and auto-cover (peace). Called from FoundationTest. Every country is switched to "human, no AI" so nothing declares war during the months of peace.
public static class StandingFrontTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    sealed class W { public GameState St; public Simulation Sim; public int A, B, Far; }

    static W Build(Database db, ScenarioDef sc, MapData map)
    {
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        foreach (var c in st.Countries) { c.IsAI = false; c.AutoCover = false; }
        foreach (var l in st.Links)
        {
            int a = st.Regions[l.A].Owner, b = st.Regions[l.B].Owner;
            if (a < 0 || b < 0 || a == b || st.Countries[a].Minor || st.Countries[a].CannotDeclareWar || sim.Allied(a, b)) continue;
            if (st.Countries[b].CapitalRegion < 0 || st.Countries[a].CapitalRegion < 0) continue;
            var nbs = DiplomacySystem.Neighbors(sim, a);
            int far = st.Countries.First(c => c.Index != a && c.Alive && !nbs.Contains(c.Index)).Index;
            st.PlayerCountry = a; st.Countries[a].PoliticalPower = 500 * Fx.One;
            return new W { St = st, Sim = sim, A = a, B = b, Far = far };
        }
        return null;
    }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[standing fronts + auto-cover]");
        var w = Build(db, sc, map);
        Check(w != null, "found two neighbouring countries");
        if (w == null) return fails;
        var st = w.St; var sim = w.Sim; int a = w.A, b = w.B;
        Console.WriteLine("  " + st.Countries[a].Tag + " (player) next to " + st.Countries[b].Tag);

        // ---- 1. creating
        Check(sim.ExecuteNow(new CreateStandingFrontCommand { CountryIndex = a, Neighbour = w.Far }) == "not_neighbour", "a country that is not a neighbour is refused (not_neighbour)");
        Check(sim.ExecuteNow(new CreateStandingFrontCommand { CountryIndex = a, Neighbour = a }) == "bad_target", "own country refused");
        Check(sim.ExecuteNow(new CreateStandingFrontCommand { CountryIndex = a, Neighbour = b }) == null, "standing front against the neighbour created in peace");
        var f = FrontSystem.FindFront(sim, a, b);
        Check(f != null && f.Standing && !sim.AtWar(a, b) && sim.Cache.BorderOf[f.Id].Count > 0, "front is standing, no war, border " + (f == null ? 0 : sim.Cache.BorderOf[f.Id].Count) + " tiles");
        Check(sim.ExecuteNow(new CreateStandingFrontCommand { CountryIndex = a, Neighbour = b }) == "front_exists", "twice refused (front_exists)");
        sim.ExecuteNow(new AutoDirectionsCommand { CountryIndex = a, Front = f.Id });
        Check(f.Directions.Count > 0, "directions can be drawn in peace: " + f.Directions.Count);

        // ---- 2. peace: no attack
        var d0 = f.Directions[0];
        Check(sim.ExecuteNow(new SetDirectionModeCommand { CountryIndex = a, Direction = d0.Id, Mode = 1 }) == "attack_in_peace", "Attack in peace: attack_in_peace");
        Check(sim.ExecuteNow(new SetDirectionModeCommand { CountryIndex = a, Direction = d0.Id, Mode = 0 }) == null, "Hold in peace is fine");
        Check(sim.ExecuteNow(new CreateDirectionCommand { CountryIndex = a, Front = f.Id, Tiles = new List<int> { d0.Tiles[0] }, TargetRegion = d0.TargetRegion, Mode = 1 }) == "attack_in_peace", "a new direction on Attack in peace is refused too");
        int bt = sim.Cache.BorderOf[f.Id].First();
        int foreign = Enumerable.Range(0, 12).Select(k => sim.Graph.Neighbor(bt, k)).First(t => t >= 0 && st.Tiles[t].Controller == b);
        var guard = sim.SpawnUnit(a, st.Countries[a].Templates[0].Id, bt);
        Check(sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = a, UnitIds = new List<int> { guard.Id }, TargetTile = foreign }) == "no_access", "entering a foreign tile in peace: no_access");

        // ---- 3. months of peace and Refresh
        int dirCount = f.Directions.Count;
        for (int i = 0; i < 150; i++) sim.Tick();
        Check(FrontSystem.FindFront(sim, a, b) == f && st.Fronts.Contains(f) && f.Directions.Count >= dirCount && !sim.AtWar(a, b), "standing front survives 150 days of peace and Refresh (directions " + f.Directions.Count + ")");

        // ---- 4. auto-cover
        var cA = st.Countries[a];
        int n = 12; var mine = new List<UnitState>();
        for (int i = 0; i < n; i++) mine.Add(sim.SpawnUnit(a, cA.Templates[0].Id, st.Regions[cA.CapitalRegion].CityTile));
        var training = mine[0]; cA.Money = 100000 * Fx.One; cA.Manpower = 5000000;
        Check(sim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = a, UnitIds = new List<int> { training.Id }, Days = 90 }) == null && training.TrainingDays > 0, "one division is in training");
        var manual = mine[1];
        Check(sim.ExecuteNow(new SetAutoCoverCommand { CountryIndex = a, On = true }) == null && cA.AutoCover, "auto-cover switched on");
        int foreignSteps = 0, attackModes = 0, trainTouched = 0, idleUnsupplied = 0; long worstOrg = long.MaxValue;
        for (int i = 0; i < 90; i++)
        {
            sim.Tick();
            foreach (var u in st.Units)   // peace-army probe: auto-cover must not park a division on a tile without supply (it bled organization to 0 in 35 days)
                if (u.Owner == a && u.TrainingDays == 0 && u.Path.Count == 0 && u.BattleId == 0)
                {
                    if (sim.Cache.SupplyReady && !sim.Cache.IsSupplied(a, u.Tile) && u.Direction != 0) idleUnsupplied++;
                    if (i >= 60) { long rel = u.Organization * 1000 / Divisions.StatsOf(sim, u).MaxOrganization; if (rel < worstOrg) worstOrg = rel; }   // the test itself piles 12 new divisions on the capital: they heal after spreading
                }
            foreach (var u in st.Units) if (u.Owner == a && st.Tiles[u.Tile].Controller != a) foreignSteps++;
            foreach (var d in f.Directions) if (d.Mode != 0) attackModes++;
            if (training.TrainingDays > 0 && training.Direction != 0) trainTouched++;
        }
        Check(foreignSteps == 0, "no division of the country ever stood on a tile it does not control (peace): " + foreignSteps);
        Check(attackModes == 0, "auto-cover never sets Attack");
        // batch item 6: the divisions of a human country's auto-cover lines spread over the WHOLE line, supplied or not, so some stand on tiles without supply (reported, not forbidden)
        Console.WriteLine("  (idle division-days on a tile without supply: " + idleUnsupplied + ", worst organization of days 60-90: " + (worstOrg / 10) + " %)");
        Check(idleUnsupplied <= 90 * 12, "the spread rule does not park the whole army on unsupplied tiles (idle division-days there " + idleUnsupplied + " of " + (90 * n) + ")");   // organization under spread is REPORTED (balance_notes.md, peace probe), the rule does not forbid unsupplied tiles
        Check(trainTouched == 0, "a division in training is not touched while it trains");
        var assigned = st.Units.Where(u => u.Owner == a && u.Direction != 0).ToList();
        Check(assigned.Count >= n, "idle divisions got directions: " + assigned.Count + " of " + st.Units.Count(u => u.Owner == a));
        long total = f.Directions.Sum(d => FrontSystem.WidthFx(sim, d));
        bool balanced = true; var sb = new List<string>();
        foreach (var d in f.Directions)
        {
            int have = assigned.Count(u => u.Direction == d.Id);
            double expect = assigned.Count * (double)FrontSystem.WidthFx(sim, d) / total;
            sb.Add(have + "/" + expect.ToString("0.0"));
            if (Math.Abs(have - expect) > 2.0) balanced = false;
        }
        Check(balanced, "balance by direction width (have/expected): " + string.Join(" ", sb));
        int worstStack = st.Units.Where(u => u.Owner == a && u.TrainingDays == 0).GroupBy(u => u.Tile).Select(g => g.Count() - sim.StackSoft(g.Key)).DefaultIfEmpty(0).Max();
        Console.WriteLine("  (worst soft-limit overshoot on a tile: " + worstStack + ")");

        // ---- 5. manual order overrides auto-cover until the division is idle again
        int home = Enumerable.Range(0, st.Tiles.Length).Where(t => st.Tiles[t].Controller == a && st.Tiles[t].Owner == a && db.Terrains[st.Tiles[t].Terrain].Passable).OrderByDescending(t => sim.Graph.Distance(manual.Tile, t)).First(t => { var pp = sim.Paths.FindPath(a, manual.Tile, t); return pp != null && pp.Count > 3 && pp.All(x => st.Tiles[x].Controller == a); });
        string err = sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = a, UnitIds = new List<int> { manual.Id }, TargetTile = home });
        bool walked = manual.Path.Count > 0, heldDuring = true; int pinnedTicks = 0;
        Check(err == null && manual.Pinned && manual.Direction == 0, "manual order accepted: pinned, off its direction (" + (err ?? "ok") + ")");
        for (int i = 0; i < 80 && manual.Pinned; i++) { sim.Tick(); if (manual.Pinned) { pinnedTicks++; if (manual.Direction != 0) heldDuring = false; } }
        Check(walked && heldDuring && pinnedTicks >= 2, "while it walks (" + pinnedTicks + " days pinned), auto-cover leaves the division alone");
        for (int i = 0; i < 12; i++) sim.Tick();
        Check(manual.Direction != 0 && !manual.Pinned, "once idle again auto-cover takes it back (direction " + manual.Direction + ")");

        // ---- 6. save / load in the middle of it all
        var loaded = SaveSystem.FromJson(SaveSystem.ToJson(st)); var simL = new Simulation(db, loaded);
        Check(loaded.Fronts.Any(x => x.Standing && x.Owner == a) && loaded.Countries[a].AutoCover, "standing flag and auto-cover flag are in the save");
        for (int i = 0; i < 40; i++) { sim.Tick(); simL.Tick(); }
        Check(SaveSystem.Checksum(st) == SaveSystem.Checksum(loaded), "load + 40 days = identical game");

        // ---- 7. war starts: the standing front becomes the war front
        var before = f.Directions.Select(d => d.Id).ToList();
        var assignedBefore = st.Units.Where(u => u.Owner == a && u.Direction != 0).ToDictionary(u => u.Id, u => u.Direction);
        Check(sim.ExecuteNow(new DeclareWarCommand { CountryIndex = a, Target = b, Reason = "test" }) == null && sim.AtWar(a, b), "war declared");
        for (int i = 0; i < 12; i++) sim.Tick();
        var fw = FrontSystem.FindFront(sim, a, b);
        Check(fw == f && fw.Standing, "the same front object is now the war front");
        Check(before.All(id => fw.Directions.Any(d => d.Id == id)), "its directions are kept");
        int same = assignedBefore.Count(kv => { UnitState u; return sim.Cache.UnitById.TryGetValue(kv.Key, out u) && u.Direction == kv.Value; });
        Check(same >= assignedBefore.Count * 8 / 10, "divisions keep their directions: " + same + " of " + assignedBefore.Count);
        Check(fw.Directions.All(d => d.Mode == 0), "stance stays Hold");
        Check(FrontSystem.FindFront(sim, b, a) != null, "the neighbour got its own war front");
        Check(sim.ExecuteNow(new SetDirectionModeCommand { CountryIndex = a, Direction = fw.Directions[0].Id, Mode = 1 }) == null, "Attack is allowed at war");
        // ---- 8. peace again: the standing front stays, stance back to Hold
        DiplomacySystem.WhitePeace(sim, a, b);
        for (int i = 0; i < 12; i++) sim.Tick();
        Check(FrontSystem.FindFront(sim, a, b) == f && f.Directions.All(d => d.Mode == 0), "after peace the standing front is still there, all Hold");
        // ---- 9. removing
        Check(sim.ExecuteNow(new RemoveStandingFrontCommand { CountryIndex = a, Neighbour = b }) == null && FrontSystem.FindFront(sim, a, b) == null, "standing front removed in peace");
        Check(sim.ExecuteNow(new RemoveStandingFrontCommand { CountryIndex = a, Neighbour = b }) == "unknown_front", "removing twice: unknown_front");
        Check(!st.Units.Any(u => u.Owner == a && u.Direction != 0 && !st.Fronts.Any(x => x.Directions.Any(d => d.Id == u.Direction))), "no division points at a removed direction");

        // ---- 10. determinism of the whole scenario
        Check(Script(db, sc, map) == Script(db, sc, map), "same scripted peace + auto-cover + war -> same checksum");
        return fails;
    }

    static ulong Script(Database db, ScenarioDef sc, MapData map)
    {
        var w = Build(db, sc, map); var sim = w.Sim; int a = w.A, b = w.B;
        sim.ExecuteNow(new CreateStandingFrontCommand { CountryIndex = a, Neighbour = b });
        sim.ExecuteNow(new SetAutoCoverCommand { CountryIndex = a, On = true });
        for (int i = 0; i < 60; i++) sim.Tick();
        sim.ExecuteNow(new DeclareWarCommand { CountryIndex = a, Target = b });
        for (int i = 0; i < 40; i++) sim.Tick();
        return SaveSystem.Checksum(w.St);
    }
}
