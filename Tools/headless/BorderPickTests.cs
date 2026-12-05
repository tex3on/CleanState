using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// HoI4-style border picking: stretches of a border, CreateFrontOnStretchCommand (the click), its error keys, the distribution of the army along the stretch.
// Called from FoundationTest. Every country is a human without AI so nothing declares war during the months of peace.
public static class BorderPickTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    sealed class W { public GameState St; public Simulation Sim; public int A, B, Far, Group; public List<UnitState> Army = new List<UnitState>(); }

    /// <summary>Two neighbouring countries A (player) and B, an army of `n` divisions formed at A's capital.</summary>
    static W Build(Database db, ScenarioDef sc, MapData map, int n)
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
            st.PlayerCountry = a;
            var w = new W { St = st, Sim = sim, A = a, B = b, Far = far };
            var cA = st.Countries[a];
            sim.ExecuteNow(new CreateGroupCommand { CountryIndex = a, Name = "Test army" });
            w.Group = cA.Groups[cA.Groups.Count - 1].Id;
            for (int i = 0; i < n; i++) { var u = sim.SpawnUnit(a, cA.Templates[0].Id, st.Regions[cA.CapitalRegion].CityTile); u.Group = w.Group; w.Army.Add(u); }
            for (int i = 0; i < 3; i++) sim.Tick();   // the supply map is computed by the first ticks (IsSupplied is false before)
            return w;
        }
        return null;
    }

    static CreateFrontOnStretchCommand Pick(W w, int neighbour, int tile, int end = -1) { return new CreateFrontOnStretchCommand { CountryIndex = w.A, Neighbour = neighbour, Group = w.Group, Tile = tile, EndTile = end }; }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[border picking: stretches, the click command, distribution]");
        var w = Build(db, sc, map, 6);
        Check(w != null, "found two neighbouring countries");
        if (w == null) return fails;
        var st = w.St; var sim = w.Sim; int a = w.A, b = w.B;
        Console.WriteLine("  " + st.Countries[a].Tag + " (player, " + w.Army.Count + " divisions) next to " + st.Countries[b].Tag);

        // ---- 1. what a stretch is
        var all = BorderStretch.All(sim, a);
        var toB = BorderStretch.Of(sim, a, b);
        Check(toB.Count > 0 && all.Count >= toB.Count, "stretches with the neighbour: " + toB.Count + " (all my borders: " + all.Count + ")");
        bool pure = true, disjoint = true;
        foreach (var s in all)
        {
            foreach (int t in s.Tiles)
            {
                bool touches = false;
                for (int d = 0; d < TileGraph.MaxDegree; d++) { int nb = sim.Graph.Neighbor(t, d); if (nb >= 0 && st.Tiles[nb].Controller == s.Enemy) touches = true; }
                if (st.Tiles[t].Controller != a || !touches) pure = false;
            }
            foreach (var o in all) if (o != s && o.Enemy == s.Enemy && o.Tiles.Intersect(s.Tiles).Any()) disjoint = false;
        }
        Check(pure, "every tile of a stretch is mine and touches that neighbour's land");
        Check(disjoint, "two stretches with one neighbour never share a tile");
        bool joined = true;   // a stretch ends only at a gap: no tile of the border with the same neighbour touches it without belonging to it
        foreach (var s in toB) foreach (int t in s.Tiles) for (int d = 0; d < TileGraph.MaxDegree; d++)
        {
            int nb = sim.Graph.Neighbor(t, d);
            if (nb >= 0 && !s.Tiles.Contains(nb) && toB.Any(o => o != s && o.Tiles.Contains(nb))) joined = false;
        }
        Check(joined, "neighbouring border tiles with the same country always sit in the same stretch");
        Check(BorderStretch.Of(sim, a, b).Select(s => string.Join(",", s.Tiles)).SequenceEqual(toB.Select(s => string.Join(",", s.Tiles))), "same answer twice (pure function of the state)");

        var big = toB.OrderByDescending(s => s.Tiles.Count(t => sim.Cache.IsSupplied(a, t))).ThenByDescending(s => s.Tiles.Count).First();   // the stretch with the most supplied tiles: divisions hold only supplied tiles
        int anchor = big.Tiles[0];

        // ---- 2. error keys (nothing may change when a click is refused)
        int interior = Enumerable.Range(0, st.Tiles.Length).First(t => st.Tiles[t].Controller == a && db.Terrains[st.Tiles[t].Terrain].Passable && Enumerable.Range(0, TileGraph.MaxDegree).All(d => { int nb = sim.Graph.Neighbor(t, d); return nb < 0 || st.Tiles[nb].Controller == a; }) && !big.Tiles.Contains(t));
        int foreignTile = Enumerable.Range(0, 12).Select(k => sim.Graph.Neighbor(anchor, k)).First(t => t >= 0 && st.Tiles[t].Controller == b);
        Check(sim.ExecuteNow(Pick(w, w.Far, anchor)) == "not_neighbour", "a country that is not a neighbour: not_neighbour");
        Check(sim.ExecuteNow(Pick(w, a, anchor)) == "bad_target", "my own country: bad_target");
        Check(sim.ExecuteNow(Pick(w, -1, anchor)) == "bad_target" && sim.ExecuteNow(Pick(w, 9999, anchor)) == "bad_target", "no such country: bad_target");
        Check(sim.ExecuteNow(Pick(w, b, interior)) == "not_border", "a tile with no foreign neighbour at all (an own-only border, the interior): not_border");
        Check(sim.ExecuteNow(Pick(w, b, foreignTile)) == "not_border", "a tile of the neighbour itself: not_border");
        Check(sim.ExecuteNow(Pick(w, b, -3)) == "bad_tile" && sim.ExecuteNow(Pick(w, b, st.Tiles.Length)) == "bad_tile", "tile outside the map: bad_tile");
        var other = all.FirstOrDefault(s => s.Enemy != b && s.Tiles.Any(t => !toB.Any(o => o.Tiles.Contains(t))));
        if (other != null) Check(sim.ExecuteNow(Pick(w, b, other.Tiles.First(t => !toB.Any(o => o.Tiles.Contains(t))))) == "not_border", "a tile that borders a DIFFERENT neighbour only: not_border");
        else Console.WriteLine("  (no tile that borders only another neighbour: that check skipped)");
        Check(sim.ExecuteNow(new CreateFrontOnStretchCommand { CountryIndex = a, Neighbour = b, Group = 9999, Tile = anchor }) == "unknown_army", "unknown army: unknown_army");
        sim.ExecuteNow(new CreateGroupCommand { CountryIndex = a, Name = "Empty" });
        int emptyGroup = st.Countries[a].Groups.Last().Id;
        string before = SaveSystem.ToJson(st);   // from here on a refused click must change nothing
        Check(sim.ExecuteNow(new CreateFrontOnStretchCommand { CountryIndex = a, Neighbour = b, Group = emptyGroup, Tile = anchor }) == "army_empty", "an army without divisions: army_empty");
        var elsewhere = toB.FirstOrDefault(s => s != big);
        if (elsewhere != null) Check(sim.ExecuteNow(Pick(w, b, anchor, elsewhere.Tiles[0])) == "not_same_stretch", "end tile on another stretch: not_same_stretch");
        else Console.WriteLine("  (the border with this neighbour is one stretch: not_same_stretch check skipped)");
        Check(SaveSystem.ToJson(st) == before, "refused clicks changed nothing in the game");

        // ---- 3. the click: whole stretch
        int groupId = w.Group;
        string err = sim.ExecuteNow(Pick(w, b, anchor));
        Check(err == null, "click on a stretch accepted: " + (err ?? "ok"));
        var f = FrontSystem.FindFront(sim, a, b);
        Check(f != null && f.Standing && !sim.AtWar(a, b), "the front against the neighbour exists, standing, no war");
        var dir = f == null ? null : f.Directions.FirstOrDefault(d => d.Group == groupId);
        Check(dir != null && dir.Mode == 0 && dir.Tiles.OrderBy(t => t).SequenceEqual(big.Tiles.OrderBy(t => t)), "ONE direction = the whole stretch (" + big.Tiles.Count + " tiles), on Hold, for the army");
        Check(dir != null && dir.TargetRegion >= 0 && st.Regions[dir.TargetRegion].Controller == b, "its target region belongs to the neighbour");
        Check(dir != null && w.Army.All(u => u.Direction == dir.Id), "every division of the army is on the new direction at once");
        Check(w.Army.All(u => u.Path.Count > 0 || dir.Tiles.Contains(u.Tile)), "and has an order already (no waiting for the next schedule)");
        Check(sim.ExecuteNow(new SetDirectionModeCommand { CountryIndex = a, Direction = dir.Id, Mode = 1 }) == "attack_in_peace", "Attack in peace is refused for it");

        int foreignSteps = 0;
        for (int i = 0; i < 260; i++)
        {
            sim.Tick();
            foreach (var u in w.Army) if (st.Tiles[u.Tile].Controller != a) foreignSteps++;
        }
        Check(foreignSteps == 0, "no division of the army ever stood on foreign land in peace: " + foreignSteps);
        var tilesUsed = w.Army.Select(u => u.Tile).ToList();
        int onStretch = w.Army.Count(u => dir.Tiles.Contains(u.Tile));
        Console.WriteLine("  (after 260 days: " + onStretch + " of " + w.Army.Count + " divisions on the stretch, " + tilesUsed.Distinct().Count() + " different tiles)");
        int suppliedTiles = dir.Tiles.Count(x => sim.Cache.IsSupplied(a, x));
        int capacity = dir.Tiles.Sum(x => sim.StackSoft(x));
        Check(onStretch >= Math.Min(w.Army.Count, capacity), "the army stands along the stretch: " + onStretch + " of " + w.Army.Count + " (" + dir.Tiles.Count + " tiles, " + suppliedTiles + " supplied, room for " + capacity + ")");
        int worst = w.Army.GroupBy(u => u.Tile).Select(g => g.Count() - sim.StackSoft(g.Key)).Max();
        Check(worst <= 0, "the soft stack limit is respected on every tile (worst overshoot " + worst + ")");
        int stretchOccupied = w.Army.Where(u => dir.Tiles.Contains(u.Tile)).Select(u => u.Tile).Distinct().Count();
        Check(dir.Tiles.Count < w.Army.Count || stretchOccupied >= onStretch, "spread out, not stacked: " + stretchOccupied + " tiles for " + onStretch + " divisions (" + dir.Tiles.Count + " tiles on the line)");

        // ---- 4. the same click twice: no second direction on the same tiles
        Check(sim.ExecuteNow(Pick(w, b, anchor)) == null && f.Directions.Count(d => d.Tiles.Intersect(big.Tiles).Any()) == 1, "clicking the same stretch again replaces the direction, never doubles it");
        dir = f.Directions.First(d => d.Group == groupId);

        // ---- 5. a part of a stretch (press on one tile, release on another)
        var far = big.Tiles.OrderByDescending(t => sim.Graph.Distance(anchor, t)).First();
        if (far != anchor)
        {
            var part = BorderStretch.Between(sim, big, anchor, far);
            Check(part != null && part.Count >= 2 && part[0] == anchor && part[part.Count - 1] == far && part.All(t => big.Tiles.Contains(t)), "the part between two tiles of a stretch: " + (part == null ? 0 : part.Count) + " tiles, ends included");
            string e2 = sim.ExecuteNow(Pick(w, b, anchor, far));
            var dir2 = f.Directions.FirstOrDefault(d => d.Group == groupId && d.Tiles.Contains(far));
            Check(e2 == null && dir2 != null && dir2.Tiles.OrderBy(t => t).SequenceEqual(part.OrderBy(t => t)), "dragging between two tiles makes a direction of exactly that part (" + (dir2 == null ? 0 : dir2.Tiles.Count) + " tiles)");
            Check(f.Directions.SelectMany(d => d.Tiles).GroupBy(t => t).All(g => g.Count() == 1), "a tile still belongs to one direction only");
        }
        else Console.WriteLine("  (one-tile stretch: drag check skipped)");

        // ---- 6. save / load keeps the army of a direction; deleting the army frees it
        var loaded = SaveSystem.FromJson(SaveSystem.ToJson(st)); var simL = new Simulation(db, loaded);
        Check(loaded.Version == GameState.CurrentVersion && GameState.CurrentVersion >= 10, "save version is at least 10 (DirectionState.Group)");
        Check(FrontSystem.FindFront(simL, a, b).Directions.Any(d => d.Group == groupId), "the army of a direction is in the save");
        for (int i = 0; i < 30; i++) { sim.Tick(); simL.Tick(); }
        Check(SaveSystem.Checksum(st) == SaveSystem.Checksum(loaded), "load + 30 days = identical game");
        Check(sim.ExecuteNow(new DeleteGroupCommand { CountryIndex = a, GroupId = groupId }) == null && f.Directions.All(d => d.Group != groupId), "deleting the army clears it from its directions");

        // ---- 7. determinism of the whole thing
        Check(Script(db, sc, map) == Script(db, sc, map), "same click + 150 days -> same checksum");

        SupplyTests(db, sc, map);
        return fails;
    }

    // ================================================================== supply of a stretch: even spacing, coverage numbers, the one-click supply point, no supply at all
    static string Join(IEnumerable<int> l) { return string.Join(",", l.Select(x => x.ToString()).ToArray()); }

    /// <summary>The stretch of A with B that has the most tiles and at least one tile without supply (null when there is none).</summary>
    static Stretch HalfSupplied(W w)
    {
        return BorderStretch.Of(w.Sim, w.A, w.B).Where(x => StretchSupply.UnsuppliedTiles(w.Sim, w.A, x.Tiles).Count > 0).OrderByDescending(x => x.Tiles.Count).FirstOrDefault();
    }

    static void SupplyTests(Database db, ScenarioDef sc, MapData map)
    {
        Console.WriteLine("[supply of a stretch: coverage, one-click supply point, even spacing]");

        // ---- A. the pure spacing rule
        Check(Join(StretchSupply.SpreadSlots(new[] { 3, 3, 3, 3, 3, 3, 3, 3, 3, 3 }, 3)) == "1,5,8", "10 tiles, 3 divisions: tiles 1,5,8 (middles of three equal parts): " + Join(StretchSupply.SpreadSlots(new[] { 3, 3, 3, 3, 3, 3, 3, 3, 3, 3 }, 3)));
        Check(Join(StretchSupply.SpreadSlots(new[] { 3, 3, 3, 3, 3, 3, 3, 3, 3 }, 3)) == "1,4,7", "9 tiles, 3 divisions: tiles 1,4,7 (spacing 3)");
        Check(Join(StretchSupply.SpreadSlots(new[] { 3, 3, 3, 3 }, 4)) == "0,1,2,3", "as many divisions as tiles: one on each");
        Check(Join(StretchSupply.SpreadSlots(new[] { 3 }, 1)) == "0", "one tile, one division");
        Check(Join(StretchSupply.SpreadSlots(new[] { 3, 3, 3 }, 5)) == "0,1,1,2,2", "3 tiles, 5 divisions: 1,2,2 (remainder spread, never all on one tile): " + Join(StretchSupply.SpreadSlots(new[] { 3, 3, 3 }, 5)));
        Check(Join(StretchSupply.SpreadSlots(new[] { 1, 1, 1 }, 5)) == "0,1,2", "soft limit of 1 per tile: only 3 of 5 fit");
        Check(Join(StretchSupply.SpreadSlots(new[] { 1, 5, 1 }, 6)) == "0,1,1,1,1,2", "a full tile hands its share to the one with room: " + Join(StretchSupply.SpreadSlots(new[] { 1, 5, 1 }, 6)));
        Check(StretchSupply.SpreadSlots(new int[0], 4).Count == 0 && StretchSupply.SpreadSlots(new[] { 3 }, 0).Count == 0, "no tile or no division: nothing");
        bool gapsOk = true;
        for (int m = 1; m <= 12; m++)
            for (int n = 1; n <= m; n++)
            {
                var sl = StretchSupply.SpreadSlots(Enumerable.Repeat(3, m).ToArray(), n);
                bool ok = sl.Count == n && sl.Distinct().Count() == n && sl.Zip(sl.Skip(1), (x, y) => y - x).All(g => g >= m / n && g <= (m + n - 1) / n);
                if (!ok) { gapsOk = false; Console.WriteLine("  spacing of " + n + " on " + m + " tiles: " + Join(sl)); }
            }
        Check(gapsOk, "for every 1 <= n <= m <= 12 the gaps between divisions are floor(m/n) or ceil(m/n) and no tile is used twice");

        // ---- B. a fresh game knows no supply yet
        var fresh = ScenarioBuilder.Build(db, sc, map); var freshSim = ScenarioBuilder.StartGame(db, fresh, sc);
        Check(!StretchSupply.Known(freshSim) && StretchSupply.BestPoint(freshSim, 0, new List<int> { 0 }).Error == "supply_unknown", "before the first day there is no supply map: supply_unknown (no false warning)");
        freshSim.Tick();
        Check(StretchSupply.Known(freshSim), "after the first day the supply map is known");
        var reloaded = new Simulation(db, SaveSystem.FromJson(SaveSystem.ToJson(fresh)));
        Check(!StretchSupply.Known(reloaded), "after a load it is unknown again until the next day (derived data, not saved)");

        // ---- C. coverage numbers and the one-click supply point on a stretch with a gap in its supply
        var w = Build(db, sc, map, 3);
        if (w == null) return;
        var st = w.St; var sim = w.Sim; int a = w.A, b = w.B;
        var half = HalfSupplied(w);
        if (half == null)
        {
            Console.WriteLine("  (every stretch of " + st.Countries[a].Tag + " is fully supplied: the one-click checks are skipped)");
        }
        else
        {
            int total = half.Tiles.Count, sup = StretchSupply.SuppliedCount(sim, a, half.Tiles), uns = StretchSupply.UnsuppliedTiles(sim, a, half.Tiles).Count;
            Console.WriteLine("  stretch with " + st.Countries[b].Tag + ": " + sup + " of " + total + " tiles supplied");
            Check(sup + uns == total && sup == half.Tiles.Count(t => sim.Cache.IsSupplied(a, t)) && uns > 0, "coverage numbers: " + sup + " supplied + " + uns + " not = " + total + " tiles");
            Check(StretchSupply.SuppliedCount(sim, a, new List<int>()) == 0, "an empty set has nothing supplied");

            st.Countries[a].Money = 100000 * Fx.One;
            var fix = StretchSupply.BestPoint(sim, a, half.Tiles);
            Check(fix.Error == null && fix.Tile >= 0 && fix.Covers > 0 && fix.Unsupplied == uns, "one-click: best tile " + fix.Tile + " would supply " + fix.Covers + " of the " + fix.Unsupplied + " tiles without supply, cost " + Fx.Format(fix.Cost, 0));
            Check(st.Tiles[fix.Tile].Owner == a && st.Tiles[fix.Tile].Controller == a && !db.Terrains[st.Tiles[fix.Tile].Terrain].IsWater && sim.Cache.SupplyPointAt(fix.Tile) == null, "the tile is mine, land, and has no point yet");
            Check(StretchSupply.BestPoint(sim, a, half.Tiles).Tile == fix.Tile, "same answer twice");
            Check(fix.Cost == SupplyPointSystem.CostMoney(sim), "the cost shown is the price of the command");

            // the errors, one by one (each changes only a number in the rules or the purse, restored right after)
            var rl = db.Rules; long money = st.Countries[a].Money;
            st.Countries[a].Money = 0;
            var e1 = StretchSupply.BestPoint(sim, a, half.Tiles);
            Check(e1.Error == "no_money" && e1.Tile == fix.Tile, "no money: no_money, and it still says where it would build");
            st.Countries[a].Money = money;
            int rg = rl.SupplyPointMaxPerRegion; rl.SupplyPointMaxPerRegion = 0;
            var e2 = StretchSupply.BestPoint(sim, a, half.Tiles); rl.SupplyPointMaxPerRegion = rg;
            Check(e2.Error == "region_limit" && e2.Tile < 0, "every region that could help is full: region_limit");
            int cg = rl.SupplyPointMaxPerCountry; rl.SupplyPointMaxPerCountry = 0;
            var e3 = StretchSupply.BestPoint(sim, a, half.Tiles); rl.SupplyPointMaxPerCountry = cg;
            Check(e3.Error == "country_limit" && e3.Tile == fix.Tile, "limit of the country: country_limit");
            var faraway = Enumerable.Range(0, st.Tiles.Length).Where(t => st.Tiles[t].Controller == w.Far && !db.Terrains[st.Tiles[t].Terrain].IsWater).Take(6).ToList();
            var e4 = StretchSupply.BestPoint(sim, a, faraway);
            Check(e4.Error == "no_supply_tile" && e4.Tile < 0, "land of another country, nothing of mine whose range reaches it: no_supply_tile");
            var supplied = half.Tiles.Where(t => sim.Cache.IsSupplied(a, t)).ToList();
            Check(supplied.Count == 0 || StretchSupply.BestPoint(sim, a, supplied).Error == "nothing_to_fix", "a fully supplied set: nothing_to_fix (the button is not shown)");
            Check(sim.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = a, Tile = fix.Tile }) == null, "BuildSupplyPointCommand on that tile is accepted");

            var next = StretchSupply.BestPoint(sim, a, half.Tiles);
            Check(next.Pending >= fix.Covers && (next.Error == "supply_under_construction" || next.Tile != fix.Tile), "the point on its way counts: " + next.Pending + " tiles already covered, error " + (next.Error ?? "none") + " (no second point for the same tiles)");
            for (int i = 0; i < rl.SupplyPointBuildDays + 2; i++) sim.Tick();
            int now = StretchSupply.SuppliedCount(sim, a, half.Tiles);
            Check(now >= sup + fix.Covers, "built: " + sup + " -> " + now + " supplied tiles (predicted at least " + (sup + fix.Covers) + ")");
            Check(StretchSupply.BestPoint(sim, a, half.Tiles).Tile != fix.Tile, "the next advice never names a tile that has a point");
        }

        // ---- D. the spread rule (batch item 6): equal spacing over the WHOLE line, then each place snaps to a better tile within a third of the spacing
        foreach (int n in new[] { 3, 7 })
        {
            var w2 = Build(db, sc, map, n);
            var big2 = BorderStretch.Of(w2.Sim, w2.A, w2.B).OrderByDescending(x => x.Tiles.Count).First();
            Check(w2.Sim.ExecuteNow(Pick(w2, w2.B, big2.Tiles[0])) == null, n + " divisions: the stretch (" + big2.Tiles.Count + " tiles) is given to the army");
            for (int i = 0; i < 160; i++) w2.Sim.Tick();
            var d2 = FrontSystem.FindFront(w2.Sim, w2.A, w2.B).Directions.First(d => d.Group == w2.Group);
            CheckSpread(w2.Sim, w2.A, d2, w2.Army, n + " divisions, real supply");
            int before = w2.Army.Sum(u => u.Tile);
            for (int i = 0; i < 40; i++) w2.Sim.Tick();
            Check(w2.Army.Sum(u => u.Tile) == before && w2.Army.All(u => u.Path.Count == 0), "settled: nobody keeps walking back and forth");
        }

        // ---- D2. the reported case: a long line with only a few supplied tiles used to get ALL divisions on those tiles and the rest of the line uncovered
        {
            var w5 = Build(db, sc, map, 9);
            var big5 = BorderStretch.Of(w5.Sim, w5.A, w5.B).OrderByDescending(x => x.Tiles.Count).First();
            Check(w5.Sim.ExecuteNow(Pick(w5, w5.B, big5.Tiles[0])) == null, "9 divisions: the longest stretch (" + big5.Tiles.Count + " tiles) is given to the army");
            var d5 = FrontSystem.FindFront(w5.Sim, w5.A, w5.B).Directions.First(d => d.Group == w5.Group);
            var line5 = StretchSupply.LineOrder(w5.Sim, d5.Tiles); int m5 = line5.Count;
            Array.Clear(w5.Sim.Cache.SuppliedFor, w5.A * w5.St.Tiles.Length, w5.St.Tiles.Length);   // craft the picture: supply on three neighbouring tiles of the line only
            for (int k = 0; k < 3; k++) w5.Sim.Cache.SuppliedFor[w5.A * w5.St.Tiles.Length + line5[Math.Min(m5 - 1, 2 + k)]] = true;
            foreach (var u in w5.Army) { u.Path.Clear(); w5.Sim.Cache.MoveUnit(u, line5[0]); }   // all nine start stacked at one end
            var plan = StretchSupply.SpreadPlan(w5.Sim, d5, w5.A);
            var planned = w5.Army.Where(u => plan.ContainsKey(u.Id)).ToList();
            var posOf = planned.Select(u => line5.IndexOf(plan[u.Id])).OrderBy(x => x).ToList();
            Console.WriteLine("  line of " + m5 + " tiles, supply on 3 of them (positions 2-4), 9 divisions: places " + Join(posOf));
            Check(planned.Count == 9 && posOf.Distinct().Count() == 9, "all nine get their own tile (never two on one tile while a free tile exists)");
            int spacing5 = m5 / 9, radius5 = spacing5 / 3;
            bool inWindows = true; for (int i = 0; i < 9; i++) if (Math.Abs(posOf[i] - (int)((2L * i + 1) * m5 / 18)) > radius5) inWindows = false;
            Check(inWindows, "every place is within a third of the spacing (" + radius5 + " tiles) of its equal-spacing slot");
            Check(posOf.Last() - posOf.First() >= (m5 * 2) / 3, "the divisions cover the WHOLE line (" + posOf.First() + " .. " + posOf.Last() + " of " + m5 + "), not the three supplied tiles");
            Check(posOf.Zip(posOf.Skip(1), (x, y) => y - x).Max() <= spacing5 + 2 * radius5 + 1, "no gap between neighbours larger than spacing + 2 x window");
        }

        // ---- E. a stretch with no supply at all: the divisions still spread over the whole line (the player decides what to do about supply: the warning and the one-click point stay)
        var w3 = Build(db, sc, map, 3);
        var rules = db.Rules; int range = rules.SupplyRangeHexes;
        try
        {
            rules.SupplyRangeHexes = 0;   // the capital supplies only its own tile
            w3.St.SupplyPoints.Clear(); w3.Sim.Cache.Rebuild();   // and no hub
            w3.Sim.Tick();
            var dead = BorderStretch.Of(w3.Sim, w3.A, w3.B).FirstOrDefault(x => StretchSupply.SuppliedCount(w3.Sim, w3.A, x.Tiles) == 0);
            if (dead == null) Console.WriteLine("  (no stretch without supply here: the zero-supply check is skipped)");
            else
            {
                string e = w3.Sim.ExecuteNow(Pick(w3, w3.B, dead.Tiles[0]));
                Check(e == null, "a stretch with 0 of " + dead.Tiles.Count + " tiles supplied: the click is accepted (the front is made)");
                var f3 = FrontSystem.FindFront(w3.Sim, w3.A, w3.B);
                var d3 = f3 == null ? null : f3.Directions.FirstOrDefault(d => d.Group == w3.Group);
                Check(d3 != null && d3.Tiles.Count == dead.Tiles.Count, "the direction exists with all " + dead.Tiles.Count + " tiles");
                for (int i = 0; i < 160; i++) w3.Sim.Tick();
                int onLine = w3.Army.Count(u => d3.Tiles.Contains(u.Tile));
                Check(onLine == w3.Army.Count, "the divisions walk to the unsupplied line and spread over it: " + onLine + " of " + w3.Army.Count + " stand on it (the supply is theirs to fix)");
                Check(w3.Army.Select(u => u.Tile).Distinct().Count() == w3.Army.Count, "one division per tile");
                Check(StretchSupply.BestPoint(w3.Sim, w3.A, d3.Tiles).Unsupplied == dead.Tiles.Count, "the advice sees all " + dead.Tiles.Count + " tiles without supply");
            }
        }
        finally { rules.SupplyRangeHexes = range; }

        // ---- F. localization: the names of the countries and seas survive regenerating the data (gen_data.py used to erase them)
        string dir = Environment.GetEnvironmentVariable("GS_DATA") ?? "Assets/StreamingAssets/Data";
        foreach (string lang in new[] { "en", "ru" })
        {
            var j = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "localization/" + lang + ".json")));
            var missing = w3.St.Countries.Where(c => string.IsNullOrEmpty((string)j[c.Tag])).Select(c => c.Tag).ToList();
            Check(missing.Count == 0, lang + ".json names every country" + (missing.Count > 0 ? " (missing: " + string.Join(",", missing.ToArray()) + ": run python Tools/regen_all.py)" : ""));
            Check(w3.St.SeaZones.Count == 0 || !string.IsNullOrEmpty((string)j["sea_1"]), lang + ".json names the seas");
        }
    }

    /// <summary>The spread rule on a settled army: one division per tile (when the line has room), places within a third of the spacing of the equal slots, and the better tile wins inside each window.</summary>
    static void CheckSpread(Simulation sim, int owner, DirectionState dir, List<UnitState> army, string label)
    {
        var line = StretchSupply.LineOrder(sim, dir.Tiles); int m = line.Count, n = army.Count;
        var at = army.Select(u => line.IndexOf(u.Tile)).OrderBy(x => x).ToList();
        Console.WriteLine("  " + label + ": " + n + " divisions on a line of " + m + " tiles (" + dir.Tiles.Count(t => sim.Cache.IsSupplied(owner, t)) + " supplied): positions " + Join(at));
        if (n > m) return;
        Check(at.All(p => p >= 0) && at.Distinct().Count() == n, label + ": every division on the line, never two on one tile while a free tile exists");
        int radius = (m / n) / 3; bool windows = true, better = true;
        for (int i = 0; i < n; i++)
        {
            int slot = (int)((2L * i + 1) * m / (2L * n));
            if (Math.Abs(at[i] - slot) > radius) windows = false;
            int bestPos = -1;
            for (int j = Math.Max(0, slot - radius); j <= Math.Min(m - 1, slot + radius); j++)
            {
                bool sj = sim.Cache.IsSupplied(owner, line[j]);
                if (bestPos < 0) { bestPos = j; continue; }
                bool sb = sim.Cache.IsSupplied(owner, line[bestPos]); int ij = StretchSupply.Importance(sim, line[j]), ib = StretchSupply.Importance(sim, line[bestPos]);
                if (sj != sb ? sj : (ij != ib ? ij > ib : line[j] < line[bestPos])) bestPos = j;
            }
            if (at[i] != bestPos) better = false;
        }
        Check(windows, label + ": every division within a third of the spacing (" + radius + " tiles) of its equal-spacing slot");
        Check(better, label + ": inside its window each division stands on the best tile (supplied first, then city / hub / port / defence, then the lowest tile index)");
    }

    static ulong Script(Database db, ScenarioDef sc, MapData map)
    {
        var w = Build(db, sc, map, 6);
        var big = BorderStretch.Of(w.Sim, w.A, w.B).OrderByDescending(s => s.Tiles.Count).First();
        w.Sim.ExecuteNow(Pick(w, w.B, big.Tiles[0]));
        for (int i = 0; i < 150; i++) w.Sim.Tick();
        return SaveSystem.Checksum(w.St);
    }
}
