using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// Captured hubs belong to the captor (batch item 2). A finished supply point follows the controller of its tile: while the captor holds land that is not theirs the hub has
// half the range (rounded down, at least 1) and no development bonus; it goes back with the tile (peace, liberation), and becomes fully theirs with the land (annexation).
// A hub still under construction is lost with the tile as before. Nothing is saved for the debuff (tile owner against hub holder). Called from FoundationTest.
public static class CapturedHubTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    sealed class W { public GameState St; public Simulation Sim; public SupplyPointState Hub; public int A, B, C, D, Tile, Region; }

    static void War(GameState st, int attacker, int defender)
    {
        var w = st.Wars.FirstOrDefault(x => x.Attackers.Contains(attacker) && x.Defenders.Contains(defender));
        if (w == null) st.Wars.Add(new WarState { Id = st.NextWarId++, Attackers = new List<int> { attacker }, Defenders = new List<int> { defender }, Started = st.Date });
    }

    /// <summary>The city tile of a big-city region: walking in does not change its controller (the siege decides), so liberation by walking cannot be tested there.</summary>
    static bool IsBigCityTile(GameState st, int tile) { int r = st.Tiles[tile].Region; return r >= 0 && st.Regions[r].BigCity && st.Regions[r].CityTile == tile; }

    /// <summary>A start hub of country A in a region of development >= 3; B, C, D = three other countries (not allied with A, not with each other) with A at war with B and C.</summary>
    static W Setup(Database db, ScenarioDef sc, MapData map)
    {
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        var w = new W { St = st, Sim = sim };
        foreach (var p in st.SupplyPoints)
        {
            int r = st.Tiles[p.Tile].Region;
            if (p.DaysLeft == 0 && r >= 0 && st.Regions[r].Development >= 3 && st.Tiles[p.Tile].Owner == p.Owner && !st.Countries[p.Owner].Minor && !IsBigCityTile(st, p.Tile)) { w.Hub = p; w.Region = r; break; }
        }
        if (w.Hub == null) throw new Exception("test setup: no hub in a region of development >= 3");
        w.A = w.Hub.Owner; w.Tile = w.Hub.Tile;
        var others = st.Countries.Where(c => c.Alive && c.Index != w.A && !sim.Allied(w.A, c.Index)).Select(c => c.Index).ToList();
        w.B = others[0]; w.C = others[1]; w.D = others[2];
        War(st, w.B, w.A); War(st, w.C, w.A);
        sim.Tick();   // the supply map
        return w;
    }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[captured hubs belong to the captor]");
        var rules = db.Rules;

        // ---- capture: the hub passes to the captor, same object, same tile
        var w = Setup(db, sc, map); var st = w.St; var sim = w.Sim; var hub = w.Hub; int id = hub.Id;
        int baseR = rules.SupplyPointBaseRange, per = rules.SupplyPointRangePerDevelopment, cap = rules.SupplyPointMaxDevelopmentBonus;
        int devA = st.Regions[w.Region].Development;
        int fullA = SupplyPointSystem.EffectiveRange(sim, hub);
        Check(fullA == baseR + Math.Min(devA * per, cap) + (int)(st.Countries[w.A].Mod(Modifiers.SupplyRange) / Fx.One) && !SupplyPointSystem.Occupied(sim, hub), "before: own hub, range " + fullA + " = base " + baseR + " + development bonus (region development " + devA + ")");
        Check(sim.Cache.IsSupplied(w.A, w.Tile) && !sim.Cache.IsSupplied(w.B, w.Tile), "before: the tile is supplied for its owner only");
        sim.Events.Clear();
        sim.SetController(w.Tile, w.B);
        Check(hub.Owner == w.B && sim.Cache.SupplyPointAt(w.Tile) == hub && st.SupplyPoints.Contains(hub) && hub.Id == id && hub.DaysLeft == 0, "capture: the finished hub passes to the captor (same point, same id)");
        Check(sim.Events.Any(e => e.Type == SimEventType.SupplyPointCaptured && e.Country == w.B && e.Other == w.Tile && e.Text == "captured:" + w.A) && !sim.Events.Any(e => e.Type == SimEventType.SupplyPointDestroyed), "capture: the log event says captured, from whom, and nothing was destroyed");
        Check(SupplyPointSystem.Occupied(sim, hub), "the captured hub is occupied (the land is not the captor's)");
        sim.Tick();
        Check(sim.Cache.IsSupplied(w.B, w.Tile) && !sim.Cache.IsSupplied(w.A, w.Tile), "the captor's supply works on the tile from the next day, the old owner's does not");
        var unit = sim.SpawnUnit(w.B, st.Countries[w.B].Templates[0].Id, w.Tile);
        sim.Tick();
        Check(unit.Supplied, "a division of the captor standing on the captured hub is supplied");

        // ---- the debuff: half the range (rounded down, at least 1), no development bonus
        int modB = (int)(st.Countries[w.B].Mod(Modifiers.SupplyRange) / Fx.One);
        int expect = Math.Max(1, (baseR + modB) / 2);
        Check(SupplyPointSystem.EffectiveRange(sim, hub) == expect && expect < fullA, "occupied range = max(1, (base + modifier) / 2) = " + expect + " (was " + fullA + ")");
        var devKeep = st.Regions[w.Region].Buildings["development"];
        st.Regions[w.Region].Buildings["development"] = 5;
        Check(SupplyPointSystem.EffectiveRange(sim, hub) == expect && SupplyPointSystem.Range(sim, hub) == baseR, "no development bonus while occupied, however developed the region is");
        st.Regions[w.Region].Buildings["development"] = devKeep;
        int baseKeep = rules.SupplyPointBaseRange; rules.SupplyPointBaseRange = 1;
        Check(SupplyPointSystem.EffectiveRange(sim, hub) >= 1 && SupplyPointSystem.EffectiveRange(sim, hub) == Math.Max(1, (1 + modB) / 2), "rounded down, but never below 1");
        rules.SupplyPointBaseRange = baseKeep;
        // the reach really follows the halved range: with every tile around held by the captor, the hub supplies fewer tiles than before
        var near = new List<int> { w.Tile };
        for (int i = 0; i < near.Count; i++) for (int d = 0; d < TileGraph.MaxDegree; d++) { int nb = sim.Graph.Neighbor(near[i], d); if (nb >= 0 && !near.Contains(nb) && st.Tiles[nb].Controller == w.A && sim.Graph.Distance(w.Tile, nb) <= fullA + 1) near.Add(nb); }
        foreach (int t in near) if (t != w.Tile) sim.SetController(t, w.B);
        int reachOccupied = StretchSupply.Reach(sim, w.B, w.Tile, SupplyPointSystem.EffectiveRange(sim, hub)).Count;
        int reachFull = StretchSupply.Reach(sim, w.B, w.Tile, fullA).Count;
        Check(reachOccupied < reachFull, "the occupied hub reaches fewer tiles than a full one on the same ground (" + reachOccupied + " < " + reachFull + ")");
        foreach (int t in near) if (t != w.Tile) sim.SetController(t, w.A);   // give the land back for the next checks

        // ---- limits: the region count does not change, the captured hub does not use up the captor's country limit
        int inRegion = SupplyPointSystem.CountInRegion(sim, w.Region);
        Check(inRegion == st.SupplyPoints.Count(p => st.Tiles[p.Tile].Region == w.Region) && inRegion >= 1, "the per-region count is the same after the capture (" + inRegion + "): a region at its limit stays at its limit");
        int countB = SupplyPointSystem.CountOf(sim, w.B), capturedB = SupplyPointSystem.CapturedCount(sim, w.B);
        Check(capturedB == 1 && SupplyPointSystem.CountOf(sim, w.A) == st.SupplyPoints.Count(p => p.Owner == w.A && st.Tiles[p.Tile].Owner == w.A), "the captured hub counts as captured for the captor and not as one of A's hubs");
        int limitKeep = rules.SupplyPointMaxPerCountry; rules.SupplyPointMaxPerCountry = countB + 1;
        int free = -1; for (int t = 0; t < st.Tiles.Length && free < 0; t++) if (st.Tiles[t].Owner == w.B && st.Tiles[t].Controller == w.B && !db.Terrains[st.Tiles[t].Terrain].IsWater && sim.Cache.SupplyPointAt(t) == null && SupplyPointSystem.CountInRegion(sim, st.Tiles[t].Region) == 0) free = t;
        st.Countries[w.B].Money = 100000 * Fx.One;
        Check(free >= 0 && new BuildSupplyPointCommand { CountryIndex = w.B, Tile = free }.Validate(sim) == null, "the captor can still build up to its country limit: the captured hub is not counted");
        rules.SupplyPointMaxPerCountry = limitKeep;
        // a region at the per-region limit: both hubs captured (or one captured) and the owner cannot build a third one there even where it still controls land
        var second = -1; for (int t = 0; t < st.Tiles.Length && second < 0; t++) if (st.Tiles[t].Region == w.Region && t != w.Tile && st.Tiles[t].Controller == w.A && sim.Cache.SupplyPointAt(t) == null && !db.Terrains[st.Tiles[t].Terrain].IsWater) second = t;
        st.Countries[w.A].Money = 100000 * Fx.One;
        if (second >= 0) { sim.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = w.A, Tile = second }); }
        int third = -1; for (int t = 0; t < st.Tiles.Length && third < 0; t++) if (st.Tiles[t].Region == w.Region && t != w.Tile && t != second && st.Tiles[t].Controller == w.A && sim.Cache.SupplyPointAt(t) == null && !db.Terrains[st.Tiles[t].Terrain].IsWater) third = t;
        Check(third >= 0 && SupplyPointSystem.CountInRegion(sim, w.Region) >= rules.SupplyPointMaxPerRegion && new BuildSupplyPointCommand { CountryIndex = w.A, Tile = third }.Validate(sim) == "region_limit", "a region whose hubs include a captured one still counts them all: the third hub is refused (region_limit)");

        // ---- a hub under construction is lost with the tile (as before), with the old event
        var under = ScenarioBuilder.Build(db, sc, map); under.SupplyPoints.Clear(); under.NextSupplyPointId = 1;
        var simU = ScenarioBuilder.StartGame(db, under, sc); War(under, w.B, w.A); simU.Tick();
        int tileU = -1; for (int t = 0; t < under.Tiles.Length && tileU < 0; t++) if (under.Tiles[t].Owner == w.A && under.Tiles[t].Controller == w.A && !db.Terrains[under.Tiles[t].Terrain].IsWater) tileU = t;
        under.Countries[w.A].Money = 100000 * Fx.One;
        Check(simU.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = w.A, Tile = tileU }) == null && simU.Cache.SupplyPointAt(tileU).DaysLeft > 0, "setup: a hub under construction");
        simU.Events.Clear(); simU.SetController(tileU, w.B);
        Check(simU.Cache.SupplyPointAt(tileU) == null && simU.Events.Any(e => e.Type == SimEventType.SupplyPointDestroyed && e.Country == w.A && e.Text == "captured") && !simU.Events.Any(e => e.Type == SimEventType.SupplyPointCaptured), "a hub under construction is destroyed with the tile (reset), event 'captured' as before");

        // ---- return on peace: white peace gives the tile back and the hub with it, the debuff is gone
        sim.Events.Clear();
        DiplomacySystem.WhitePeace(sim, w.A, w.B);
        Check(hub.Owner == w.A && !SupplyPointSystem.Occupied(sim, hub) && SupplyPointSystem.EffectiveRange(sim, hub) == fullA, "peace: the hub is back with its owner at its full range (" + fullA + ")");
        Check(sim.Events.Any(e => e.Type == SimEventType.SupplyPointCaptured && e.Country == w.A && e.Text == "returned:" + w.B), "peace: the log event says returned");
        // liberation without a treaty: captured again, then retaken by the owner's units (SetController to the tile's owner)
        War(st, w.B, w.A);
        sim.SetController(w.Tile, w.B); sim.SetController(w.Tile, w.A);
        Check(hub.Owner == w.A && sim.Cache.SupplyPointAt(w.Tile) == hub, "liberation: the hub returns with the tile");

        // ---- annexation (a deal): the captured hub becomes fully the captor's, the debuff disappears
        sim.SetController(w.Tile, w.B);
        int regionTiles = st.Regions[w.Region].Tiles.Count;
        DiplomacySystem.TransferRegion(sim, w.Region, w.B);
        int fullB = SupplyPointSystem.Range(sim, hub) + modB;
        Check(hub.Owner == w.B && !SupplyPointSystem.Occupied(sim, hub) && SupplyPointSystem.EffectiveRange(sim, hub) == fullB && fullB == baseR + Math.Min(st.Regions[w.Region].Development * per, cap) + modB, "annexation: the hub is fully the captor's, range " + fullB + " with the development bonus, no debuff");
        Check(sim.Cache.SupplyPointAt(w.Tile) == hub && regionTiles > 0, "annexation: the hub stays on its tile");

        // ---- simultaneous capture, chains of capture, allied access
        var w2 = Setup(db, sc, map); var s2 = w2.St; var sm = w2.Sim;
        var pair = s2.SupplyPoints.Where(p => p.DaysLeft == 0 && !IsBigCityTile(s2, p.Tile)).Take(2).ToList();
        var captors = new List<int> { w2.B, w2.C, w2.D };
        int cap0 = captors.First(x => x != pair[0].Owner), cap1 = captors.First(x => x != pair[1].Owner && x != cap0);
        int own0 = pair[0].Owner, own1 = pair[1].Owner;
        sm.SetController(pair[0].Tile, cap0); sm.SetController(pair[1].Tile, cap1);   // two hubs, two captors, one tick
        Check(pair.Count == 2 && pair[0].Owner == cap0 && pair[1].Owner == cap1 && own0 >= 0 && own1 >= 0, "simultaneous capture of two hubs by two countries in one tick: each goes to its own captor");
        sm.SetController(pair[0].Tile, own0); sm.SetController(pair[1].Tile, own1);
        Check(pair[0].Owner == own0 && pair[1].Owner == own1, "both go back to their owners with their tiles");
        War(s2, w2.C, w2.B);
        var h = w2.Hub;
        sm.SetController(h.Tile, w2.B);
        sm.SetController(h.Tile, w2.C);   // the captor of the tile loses it to another enemy in the same tick: the hub follows
        Check(h.Owner == w2.C && SupplyPointSystem.Occupied(sm, h), "captured twice in one tick: the last captor holds it");
        // allied access: an ally of the owner walks onto the tile and liberates it (the result is the owner, not the ally)
        s2.Alliances.Add(new List<int> { w2.A, w2.D });
        var war = s2.Wars.First(x => x.Attackers.Contains(w2.C) && x.Defenders.Contains(w2.A)); if (!war.Defenders.Contains(w2.D)) war.Defenders.Add(w2.D);
        sm.Cache.InvalidateNetwork();
        int lib = Logistics.OccupyResult(sm, w2.D, h.Tile);
        Check(lib == w2.A, "allied access: an ally of the owner liberates the tile for the OWNER (" + lib + " = " + w2.A + ")");
        sm.SetController(h.Tile, lib);
        Check(h.Owner == w2.A && !SupplyPointSystem.Occupied(sm, h), "allied liberation: the hub returns to the owner, not to the ally");

        // ---- upkeep follows the holder, removal by the holder
        var w3 = Setup(db, sc, map); var s3 = w3.St; var s3m = w3.Sim;
        s3m.SetController(w3.Tile, w3.B);
        long upB = Economy.SupplyUpkeep(s3m, w3.B), upA = Economy.SupplyUpkeep(s3m, w3.A);
        Check(upB >= Fx.FromDouble(rules.SupplyPointUpkeepPerDay) && upA == Fx.FromDouble(rules.SupplyPointUpkeepPerDay) * s3.SupplyPoints.Count(p => p.Owner == w3.A && p.DaysLeft == 0), "the captor pays the upkeep of the captured hub, the old owner no longer does");
        Check(s3m.ExecuteNow(new RemoveSupplyPointCommand { CountryIndex = w3.A, Tile = w3.Tile }) == "no_supply_point" && s3m.ExecuteNow(new RemoveSupplyPointCommand { CountryIndex = w3.B, Tile = w3.Tile }) == null, "only the holder can demolish a captured hub");

        // ---- determinism and save / load with a captured hub
        Func<ulong> run = () =>
        {
            var x = Setup(db, sc, map); x.Sim.SetController(x.Tile, x.B);
            for (int i = 0; i < 90; i++) x.Sim.Tick();
            return SaveSystem.Checksum(x.St);
        };
        Check(run() == run(), "the same capture and 90 days -> the same checksum");
        var w4 = Setup(db, sc, map); w4.Sim.SetController(w4.Tile, w4.B);
        for (int i = 0; i < 5; i++) w4.Sim.Tick();
        var loaded = SaveSystem.FromJson(SaveSystem.ToJson(w4.St)); var simL = new Simulation(db, loaded);
        var lh = simL.Cache.SupplyPointAt(w4.Tile);
        Check(lh != null && lh.Owner == w4.B && SupplyPointSystem.Occupied(simL, lh) && SupplyPointSystem.EffectiveRange(simL, lh) == SupplyPointSystem.EffectiveRange(w4.Sim, w4.Hub), "save / load: the captured hub keeps its holder and the debuff (derived, nothing extra saved)");
        for (int i = 0; i < 60; i++) { w4.Sim.Tick(); simL.Tick(); }
        Check(SaveSystem.Checksum(w4.St) == SaveSystem.Checksum(loaded), "continuing after the load gives an identical game");
        return fails;
    }
}
