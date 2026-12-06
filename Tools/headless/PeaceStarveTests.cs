using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// Divisions starving in peace (balance flag P6): the AI rules of Rules.AiPeaceUnsuppliedDays (an idle division without supply for 5 days walks to the nearest supplied own tile; one that
// cannot reach any, e.g. standing on the land of a country it is neither allied nor at war with after a peace deal, is recalled to the capital like after a white peace) and
// Rules.AiAnnexHubDays (a hub on the city tile of a region annexed in the last N days; OFF in the shipped rules, measured and not kept: see balance_notes.md). Also UnitState.UnsuppliedDays.
// Called from FoundationTest.
public static class PeaceStarveTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[peace starvation: AI sends starving divisions home]");
        var rules = db.Rules; int savedDays = rules.AiPeaceUnsuppliedDays, savedAnnex = rules.AiAnnexHubDays;
        try
        {
            Check(savedDays == 5, "rules: aiPeaceUnsuppliedDays = 5 (shipped)");
            Check(savedAnnex == 0, "rules: aiAnnexHubDays = 0 (shipped: the annex hub is measured but off)");
            Check(GameState.CurrentVersion >= 12, "save version is at least 12 (UnitState.UnsuppliedDays)");

            // ---- a trapped division: stands deep inside the land of a country it is neither allied nor at war with
            foreach (int days in new[] { 5, 0 })
            {
                rules.AiPeaceUnsuppliedDays = days;
                var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
                var a = st.Countries.First(c => c.Tag == "LAB"); int ai = a.Index;
                int trapTile = -1, owner = -1;
                for (int t = 0; t < st.Tiles.Length && trapTile < 0; t++)
                {
                    int b = st.Tiles[t].Controller;
                    if (b < 0 || b == ai || sim.Allied(ai, b) || sim.AtWar(ai, b) || sim.IsAtAnyWar(ai) || db.Terrains[st.Tiles[t].Terrain].IsWater || !st.Countries[b].Alive) continue;
                    bool inside = true;
                    for (int d = 0; d < TileGraph.MaxDegree && inside; d++) { int nb = sim.Graph.Neighbor(t, d); if (nb >= 0 && sim.CanEnter(ai, nb)) inside = false; }
                    if (inside && sim.CanEnter(ai, t)) { /* standing there is possible only by an earlier alliance: fine, we place the unit by hand */ }
                    if (inside) { trapTile = t; owner = b; }
                }
                Check(trapTile >= 0, "found a tile of a stranger with no enterable neighbour (country " + (owner >= 0 ? st.Countries[owner].Tag : "-") + ")");
                if (trapTile < 0) continue;
                var u = sim.SpawnUnit(ai, a.Templates[0].Id, trapTile);
                int uid = u.Id;
                for (int i = 0; i < 6; i++) sim.Tick();
                Check(u.UnsuppliedDays >= 5 && !u.Supplied, "after 6 days the trapped division has " + u.UnsuppliedDays + " unsupplied days and is not supplied");
                for (int i = 0; i < 20; i++) sim.Tick();
                UnitState now = st.Units.FirstOrDefault(x => x.Id == uid);
                if (days == 5) Check(now != null && st.Tiles[now.Tile].Controller == ai && st.Tiles[now.Tile].Owner == ai, "rule on: after 26 days the trapped division is back on its own land (tile " + (now != null ? now.Tile.ToString() : "dead") + ")");
                else Check(now != null && st.Tiles[now.Tile].Controller == owner && now.UnsuppliedDays >= 20, "rule off (aiPeaceUnsuppliedDays 0): the division is still on the stranger's land, " + (now != null ? now.UnsuppliedDays : 0) + " unsupplied days");
            }
            rules.AiPeaceUnsuppliedDays = 5;

            // ---- an idle division on own unsupplied land is put on the road to supply
            {
                var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
                var a = st.Countries.First(c => c.Tag == "LAB"); int ai = a.Index; sim.Tick();
                int far = -1;
                for (int t = 0; t < st.Tiles.Length && far < 0; t++)
                    if (st.Tiles[t].Owner == ai && st.Tiles[t].Controller == ai && !db.Terrains[st.Tiles[t].Terrain].IsWater && db.Terrains[st.Tiles[t].Terrain].Passable && !sim.Cache.IsSupplied(ai, t) && sim.Cache.UnitsAt(t).Count == 0
                        && sim.Paths.FindNearest(ai, t, q => st.Tiles[q].Controller == ai && sim.Cache.IsSupplied(ai, q), 5) != null) far = t;   // a few steps from supply, so the walk ends before the war of day 58
                Check(far >= 0, "LAB has an own tile outside its supply network, a few steps from it");
                if (far >= 0)
                {
                    var u = sim.SpawnUnit(ai, a.Templates[0].Id, far); int uid = u.Id; int minDays = int.MaxValue, maxDays = 0;
                    for (int i = 0; i < 40; i++)
                    {
                        sim.Tick(); if (sim.IsAtAnyWar(ai)) break;
                        var x = st.Units.FirstOrDefault(q => q.Id == uid); if (x == null) break;
                        maxDays = Math.Max(maxDays, x.UnsuppliedDays);
                    }
                    var fin = st.Units.FirstOrDefault(q => q.Id == uid);
                    Check(fin != null && fin.Strength > 0, "the division is alive after the walk (peak " + maxDays + " unsupplied days)");
                    // the AI (this rule, or its older "spread to supplied border tiles" rule, whichever thinks first) puts it on the road; a long road may still be under way after 40 days
                    Check(fin != null && (fin.Path.Count > 0 || fin.Supplied) && fin.Strength > 90 * Fx.One, "it is walking to supply (path " + (fin != null ? fin.Path.Count : -1) + " tiles) or already supplied, strength " + (fin != null ? fin.Strength / Fx.One : -1) + " %");
                }
            }

            // ---- the counter is saved
            {
                var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
                var a = st.Countries.First(c => c.Tag == "TAR");
                var u = sim.SpawnUnit(a.Index, a.Templates[0].Id, st.Regions[a.CapitalRegion].CityTile); u.UnsuppliedDays = 7;
                var loaded = SaveSystem.FromJson(SaveSystem.ToJson(st));
                Check(loaded.Units.First(x => x.Id == u.Id).UnsuppliedDays == 7, "UnitState.UnsuppliedDays survives save / load");
            }

            // ---- the annex hub (optional rule): a hub on the city tile of a region annexed in the last N days, never later, never without money
            {
                rules.AiAnnexHubDays = 60;
                var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
                var a = st.Countries.First(c => c.Tag == "TAR"); int ai = a.Index;
                var other = st.Countries.First(c => c.Tag == "SOI");
                int ri = -1; for (int i = 0; i < st.Regions.Count && ri < 0; i++) if (st.Regions[i].Owner == other.Index && st.Regions[i].CityTile >= 0 && i != other.CapitalRegion && SupplyPointSystem.CountInRegion(sim, i) == 0) ri = i;
                Check(ri >= 0, "SOI has a region without a hub to give away");
                if (ri >= 0)
                {
                    var r = st.Regions[ri]; a.Money = 5000 * Fx.One;
                    DiplomacySystem.TransferRegion(sim, ri, ai);
                    Check(r.UnrestDays == rules.WarAnnexUnrestDays && sim.Cache.SupplyPointAt(r.CityTile) == null, "annexed: unrest timer " + r.UnrestDays + ", no hub yet");
                    for (int i = 0; i < 8; i++) sim.Tick();
                    var hub = sim.Cache.SupplyPointAt(r.CityTile);
                    Check(hub != null && hub.Owner == ai, "within one AI think a hub stands (or is being built) on the city tile of the annexed region");

                    // a region annexed longer ago than the window gets nothing
                    var st2 = ScenarioBuilder.Build(db, sc, map); var sim2 = ScenarioBuilder.StartGame(db, st2, sc);
                    var a2 = st2.Countries.First(c => c.Tag == "TAR"); a2.Money = 5000 * Fx.One;
                    DiplomacySystem.TransferRegion(sim2, ri, a2.Index); var r2 = st2.Regions[ri];
                    r2.UnrestDays = rules.WarAnnexUnrestDays - 61;
                    for (int i = 0; i < 8; i++) sim2.Tick();
                    Check(sim2.Cache.SupplyPointAt(r2.CityTile) == null, "a region annexed 61 days ago gets no hub");

                    // and the switch: with the rule at 0 nothing is built
                    rules.AiAnnexHubDays = 0;
                    var st3 = ScenarioBuilder.Build(db, sc, map); var sim3 = ScenarioBuilder.StartGame(db, st3, sc);
                    var a3 = st3.Countries.First(c => c.Tag == "TAR"); a3.Money = 5000 * Fx.One;
                    DiplomacySystem.TransferRegion(sim3, ri, a3.Index);
                    for (int i = 0; i < 8; i++) sim3.Tick();
                    Check(sim3.Cache.SupplyPointAt(st3.Regions[ri].CityTile) == null, "aiAnnexHubDays 0: no hub");
                }
            }
        }
        finally { rules.AiPeaceUnsuppliedDays = savedDays; rules.AiAnnexHubDays = savedAnnex; }
        return fails;
    }
}
