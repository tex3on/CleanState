using System; using System.Linq; using System.Collections.Generic; using GS.Core;
// Foundation checks for O1/O4: data, templates, development, links, sea zones, fronts, directions, siege, determinism with commands.
public static class Ext { public static int Regions0(this CountryState c, GameState s) { return s.Regions[c.CapitalRegion].CityTile; } }
public static class FoundationTest {
  static int fails = 0;
  static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }
  public static int Main(string[] args) {
    string data = (System.Environment.GetEnvironmentVariable("GS_DATA") ?? "Assets/StreamingAssets/Data");
    var db = DataLoader.LoadDatabase(data);
    MapData map; var sc = DataLoader.LoadScenario(data, "zemlya", out map);
    var errs = DataValidator.Validate(db, sc);
    foreach (var e in errs) Console.WriteLine("DATA ERROR: " + e);
    Check(errs.Count == 0, "data validator clean");
    var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);

    Console.WriteLine("[state]");
    Check(st.Links.Count > 500, "links built: " + st.Links.Count);
    Check(st.SeaZones.Count == 32 && st.SeaZones.All(z => z.Tiles.Count > 0), "sea zones: " + st.SeaZones.Count);
    Check(st.SeaZones.Count(z => z.Neighbors.Count > 0) > 25, "sea zone graph connected-ish");
    Check(st.Regions.Count(r => r.BigCity) > 30 && st.Regions.Where(r => r.BigCity).All(r => r.CityZone.Count >= 2), "big cities with zones: " + st.Regions.Count(r => r.BigCity));
    Check(st.Regions.Count(r => r.Development > 0) > 100, "development levels present");
    int lat = sim.Cache.CountryByTag["LAT"]; var latC = st.Countries[lat];
    Check(latC.Spirits.Contains("spirit_lat_homeland") && latC.Mod(Modifiers.HomeDefense) == 200, "LAT spirit applied (home_defense=" + latC.Mod(Modifiers.HomeDefense) + ")");
    Check(latC.Templates.Count >= 2, "templates: " + string.Join(",", latC.Templates.Select(t => t.Name)));
    var tpl = latC.Templates[0]; var stats = sim.Cache.Stats(lat, tpl.Id, null);
    Console.WriteLine("  LAT " + tpl.Name + ": atk " + Fx.Format(stats.Attack) + " def " + Fx.Format(stats.Defense) + " org " + Fx.Format(stats.MaxOrganization) + " days/hex " + Fx.Format(stats.DaysPerHex) + " cost " + Fx.Format(stats.CostProduction) + "/$" + Fx.Format(stats.CostMoney) + "/mp " + stats.Manpower + " cat " + stats.Category);
    Check(stats.Valid && stats.Attack > 0 && stats.Manpower > 0, "template stats valid");

    Console.WriteLine("[development / roads]");
    // find a hills/forest tile and compare step cost at dev 0 vs dev 5
    int tile = -1;
    for (int t = 0; t < st.Tiles.Length && tile < 0; t++) if (st.Tiles[t].Region >= 0 && db.Terrains[st.Tiles[t].Terrain].MoveCostFx >= 1500) { int n = sim.Graph.Neighbor(t, 0); if (n >= 0 && st.Tiles[n].Region == st.Tiles[t].Region) tile = t; }
    var reg = st.Regions[st.Tiles[tile].Region]; int from = sim.Graph.Neighbor(tile, 0);
    int keep = reg.BuildingCount("development");
    reg.Buildings["development"] = 0; long c0 = Logistics.StepCost(sim, from, tile);
    reg.Buildings["development"] = 5; long c5 = Logistics.StepCost(sim, from, tile);
    reg.Buildings["development"] = keep;
    Check(c5 < c0 && c0 >= 1500 && c5 >= Fx.One, "development cuts terrain penalty: " + c0 + " -> " + c5);
    var link = st.Links.First(l => l.Road == 0); long before = 0;
    int ta = -1, tb = -1;
    for (int t = 0; t < st.Tiles.Length && ta < 0; t++) if (st.Tiles[t].Region == link.A) for (int d = 0; d < TileGraph.MaxDegree; d++) { int n = sim.Graph.Neighbor(t, d); if (n >= 0 && st.Tiles[n].Region == link.B) { ta = t; tb = n; break; } }
    before = Logistics.StepCost(sim, ta, tb); link.Road = 3; link.Rail = 1; long after = Logistics.StepCost(sim, ta, tb); link.Road = 0; link.Rail = 0;
    Check(after < before, "road+rail speed up border crossing: " + before + " -> " + after);

    Console.WriteLine("[commands: two human players]");
    // two neighbours at war, both human
    int a = -1, b = -1;
    foreach (var l in st.Links) { int oa = st.Regions[l.A].Owner, ob = st.Regions[l.B].Owner; if (oa >= 0 && ob >= 0 && oa != ob && !st.Countries[oa].CannotDeclareWar && !st.Countries[ob].CannotDeclareWar && !sim.Allied(oa, ob) && !st.Countries[oa].Minor) { a = oa; b = ob; break; } }
    st.Countries[a].IsAI = false; st.Countries[b].IsAI = false; st.Countries[a].AutoCover = false; st.Countries[b].AutoCover = false;
    Console.WriteLine("  players: " + st.Countries[a].Tag + " vs " + st.Countries[b].Tag);
    st.Countries[a].PoliticalPower = 500 * Fx.One; st.Countries[a].Money = 100000 * Fx.One; st.Countries[a].Manpower = 5000000;
    foreach (var res in db.Resources) st.Countries[a].ResourceStock[res.Id] = 1000 * Fx.One;
    var ca = st.Countries[a];
    var inf = db.Units.Where(u => !u.Support && u.Category == "infantry" && RecruitCommand.UnitAvailable(sim, ca, u)).OrderBy(u => u.Era).First().Id;
    string err = sim.ExecuteNow(new SaveTemplateCommand { CountryIndex = a, Name = "Test div", Battalions = Enumerable.Repeat(inf, 4).ToList() });
    Check(err == null, "SaveTemplate ok");
    err = sim.ExecuteNow(new SaveTemplateCommand { CountryIndex = a, Name = "Bad", Battalions = Enumerable.Repeat(inf, 10).ToList() });
    Check(err == "tpl_too_many_battalions", "10 battalions rejected: " + err);
    int myTpl = ca.Templates.Last().Id;
    Check(sim.Cache.Stats(a, myTpl, null).Attack < sim.Cache.Stats(a, ca.Templates[0].Id, null).Attack, "4-battalion division weaker than 9");
    err = sim.ExecuteNow(new RecruitCommand { CountryIndex = a, Region = ca.CapitalRegion, Template = myTpl });
    Check(err == null && ca.Recruitment.Count == 1, "recruit by template: " + err);
    err = sim.ExecuteNow(new DeleteTemplateCommand { CountryIndex = a, TemplateId = myTpl });
    Check(err == "template_in_use", "cannot delete template in queue: " + err);
    err = sim.ExecuteNow(new DeclareWarCommand { CountryIndex = a, Target = b });
    Check(err == null && sim.AtWar(a, b), "war declared: " + err);
    for (int i = 0; i < 12; i++) sim.Tick();
    var front = FrontSystem.FindFront(sim, a, b);
    Check(front != null, "front auto-created");
    if (front != null) {
      var segs = sim.Cache.Segments[front.Id];
      Console.WriteLine("  front " + front.Id + ": border " + sim.Cache.BorderOf[front.Id].Count + " hexes, " + segs.Count + " segment(s)");
      var seg = segs.OrderByDescending(x => x.Count).First();
      var tiles = seg.Take(5).ToList();
      int target = FrontSystem.MostCommonEnemyRegion(sim, front, tiles);
      Check(target >= 0, "target region found");
      err = sim.ExecuteNow(new CreateDirectionCommand { CountryIndex = a, Front = front.Id, Tiles = tiles, TargetRegion = target, Name = "North", Mode = 1 });
      Check(err == null && front.Directions.Count == 1, "direction created: " + err);
      err = sim.ExecuteNow(new CreateDirectionCommand { CountryIndex = b, Front = front.Id, Tiles = tiles, TargetRegion = target });
      Check(err == "unknown_front", "enemy cannot edit my front: " + err);
      var dir = front.Directions[0];
      err = sim.ExecuteNow(new SetMainOperationCommand { CountryIndex = a, Direction = dir.Id });
      Console.WriteLine("  main operation: width " + dir.Tiles.Count + ", enemy est " + FrontSystem.EnemyEstimate(sim, front, dir).Total + " -> " + (err ?? "allowed"));
      Check(err == null || err.StartsWith("main_"), "main-op rule gives a reason or passes");
      var cb = st.Countries[b];
      foreach (var tt in FrontSystem.WatchTiles(sim, front, dir).Where(t => st.Tiles[t].Controller == b).Take(3)) sim.SpawnUnit(b, cb.Templates[0].Id, tt);
      foreach (var u in st.Units.Where(u => u.Owner == a).Take(2)) { }
      var est = FrontSystem.EnemyEstimate(sim, front, dir);
      err = sim.ExecuteNow(new SetMainOperationCommand { CountryIndex = a, Direction = dir.Id });
      Check(est.Total >= db.Rules.MainOpMinEnemyDivisions ? err == null && dir.Main : err == "main_too_few_enemies", "main op follows the rule with " + est.Total + " enemy divisions (visible " + est.Visible + " hidden " + est.Hidden + "): " + (err ?? "ok"));
      for (int i = 0; i < 30; i++) sim.Tick();
      int onDir = st.Units.Count(u => u.Owner == a && u.Direction == dir.Id);
      Check(onDir > 0, "divisions auto-assigned to the direction: " + onDir + " of " + st.Units.Count(u => u.Owner == a));
      var moved = st.Units.Where(u => u.Owner == a && u.Direction == dir.Id).Count(u => dir.Tiles.Contains(u.Tile) || u.Path.Count > 0 || sim.Graph.Distance(u.Tile, dir.Tiles[0]) < 12);
      Check(moved > 0, "assigned divisions head for / stand on the segment");
      // manual pin
      var one = st.Units.First(u => u.Owner == a);
      sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = a, UnitIds = new List<int> { one.Id }, TargetTile = ca.Regions0(st) });
      Check(one.Pinned && one.Direction == 0, "manual move pins the division");
    }

    Console.WriteLine("[siege]");
    // teleport a division from a onto an enemy big city whose defenders are gone
    var city = st.Regions.First(r => r.Owner == b && r.BigCity && r.Controller == b);
    int ri = st.Regions.IndexOf(city);
    foreach (var u in st.Units.Where(u => sim.Cache.UnitsAt(city.CityTile).Contains(u)).ToArray()) sim.DestroyUnit(u);
    var inv = st.Units.First(u => u.Owner == a); inv.Path.Clear(); inv.BattleId = 0; sim.Cache.MoveUnit(inv, city.CityTile);
    int oblast = city.Tiles.First(t => !city.CityZone.Contains(t));
    var inv2 = sim.SpawnUnit(a, ca.Templates[0].Id, oblast); Logistics.Occupy(sim, inv2, oblast);
    Check(st.Tiles[oblast].Controller == b, "oblast hex NOT taken while the city holds");
    Logistics.Occupy(sim, inv, city.CityTile);
    Check(st.Tiles[city.CityTile].Controller == b, "city hex not flipped by walking in");
    long need = Fx.FromDouble(db.Rules.SiegeBaseDays + db.Rules.SiegeDaysPerFort * Logistics.FortOf(sim, city) + db.Rules.SiegeDaysPerDevelopment * city.Development);
    int days = 0; while (st.Tiles[city.CityTile].Controller == b && days < 60) { inv.Path.Clear(); inv.BattleId = 0; sim.Tick(); days++; if (!sim.Cache.UnitById.ContainsKey(inv.Id)) break; }
    Console.WriteLine("  siege took " + days + " days (needed " + Fx.Format(need) + ")");
    if (sim.Cache.UnitById.ContainsKey(inv.Id) || st.Tiles[city.CityTile].Controller == a) {
      Check(st.Tiles[city.CityTile].Controller == a, "city captured after the siege");
      Check(city.Tiles.All(t => st.Tiles[t].Controller == a || st.Tiles[t].Controller != b), "whole region flipped with the city");
    } else Console.WriteLine("  (besieger was destroyed by the defenders: acceptable)");

    Console.WriteLine("[supply points]");
    var stS = ScenarioBuilder.Build(db, sc, map);
    int startHubs = stS.SupplyPoints.Count;
    var rl = db.Rules; long spCost = Fx.FromDouble(rl.SupplyPointCostMoney);
    Check(stS.SupplyPoints.Count == sc.SupplyPoints.Count && stS.SupplyPoints.Count > 0 && !db.BuildingById.ContainsKey("supply_hub"), "the scenario's start hubs exist, no supply_hub building (" + stS.SupplyPoints.Count + ")");
    stS.SupplyPoints.Clear(); stS.NextSupplyPointId = 1;   // the mechanics below are tested on a bare map (the start hubs are covered by StartHubTests)
    var simS = ScenarioBuilder.StartGame(db, stS, sc);
    simS.Tick();
    // a country with own land that is out of supply and "deep" (all tiles within 5 steps are its own land): the point there changes the supply picture
    Func<int, int, int, bool> deep = (cnt, t0, radius) => {
      var seen = new HashSet<int> { t0 }; var frontier = new List<int> { t0 };
      for (int r = 0; r < radius; r++) {
        var next = new List<int>();
        foreach (int t in frontier) for (int d = 0; d < TileGraph.MaxDegree; d++) {
          int nb = simS.Graph.Neighbor(t, d); if (nb < 0 || !seen.Add(nb)) continue;
          if (stS.Tiles[nb].Controller != cnt || db.Terrains[stS.Tiles[nb].Terrain].IsWater) return false;
          next.Add(nb);
        }
        frontier = next;
      }
      return true;
    };
    int X = -1, pt = -1;
    foreach (int cIdx in Enumerable.Range(0, stS.Countries.Count).OrderByDescending(i => stS.Tiles.Count(t => t.Controller == i))) {
      for (int t = 0; t < stS.Tiles.Length && pt < 0; t++) {
        if (stS.Tiles[t].Controller != cIdx || stS.Tiles[t].Owner != cIdx || db.Terrains[stS.Tiles[t].Terrain].IsWater || simS.Cache.IsSupplied(cIdx, t)) continue;
        int rg = stS.Tiles[t].Region; if (rg < 0 || stS.Regions[rg].CityTile == t || rg == stS.Countries[cIdx].CapitalRegion) continue;
        if (deep(cIdx, t, 5)) pt = t;
      }
      if (pt >= 0) { X = cIdx; break; }
    }
    Check(pt >= 0, "found an unsupplied deep inland tile for a supply point (country " + (X >= 0 ? stS.Countries[X].Tag : "?") + ")");
    var cxs = stS.Countries[X]; cxs.Money = 100000 * Fx.One;
    var regS = stS.Regions[stS.Tiles[pt].Region];
    Func<int> suppliedCount = () => Enumerable.Range(0, stS.Tiles.Length).Count(t => simS.Cache.IsSupplied(X, t));
    long m0 = cxs.Money;
    err = simS.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = X, Tile = pt });
    Check(err == null && stS.SupplyPoints.Count == 1 && simS.Cache.SupplyPointAt(pt) != null, "supply point ordered: " + err);
    Check(m0 - cxs.Money == spCost && spCost > 0, "money spent: " + Fx.Format(m0 - cxs.Money));
    Check(stS.SupplyPoints[0].DaysLeft == rl.SupplyPointBuildDays && rl.SupplyPointBuildDays > 1, "construction days: " + stS.SupplyPoints[0].DaysLeft);
    regS.Buildings["development"] = 0;
    simS.Tick();
    int cBuilding = suppliedCount();
    Check(stS.SupplyPoints[0].DaysLeft == rl.SupplyPointBuildDays - 1 && !simS.Cache.IsSupplied(X, pt), "DaysLeft counts down; an unfinished point supplies nothing");
    bool built = false;
    for (int i = 0; i < rl.SupplyPointBuildDays + 2 && stS.SupplyPoints[0].DaysLeft > 0; i++) { simS.Tick(); foreach (var e in simS.Events) if (e.Type == SimEventType.SupplyPointBuilt && e.Other == pt) built = true; }
    Check(stS.SupplyPoints[0].DaysLeft == 0 && built, "point finishes after " + rl.SupplyPointBuildDays + " days (event emitted)");
    int cActive0 = suppliedCount();
    Check(simS.Cache.IsSupplied(X, pt) && cActive0 > cBuilding, "finished point supplies its tile and surroundings: " + cBuilding + " -> " + cActive0 + " tiles");
    regS.Buildings["development"] = 5; simS.Tick(); int cActive5 = suppliedCount();
    int expect5 = rl.SupplyPointBaseRange + Math.Min(5 * rl.SupplyPointRangePerDevelopment, rl.SupplyPointMaxDevelopmentBonus);
    Check(SupplyPointSystem.Range(simS, stS.SupplyPoints[0]) == expect5 && expect5 > rl.SupplyPointBaseRange, "range at development 5 = " + expect5);
    Check(cActive5 > cActive0, "range grows with development: " + cActive0 + " -> " + cActive5 + " supplied tiles");
    regS.Buildings["development"] = 0; simS.Tick();
    Check(SupplyPointSystem.Range(simS, stS.SupplyPoints[0]) == rl.SupplyPointBaseRange && suppliedCount() == cActive0, "range back to base at development 0");

    // validation
    int sameReg = regS.Tiles.First(t => t != pt && stS.Tiles[t].Controller == X && !db.Terrains[stS.Tiles[t].Terrain].IsWater);
    err = simS.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = X, Tile = pt }); Check(err == "already_has_point", "second point on a tile rejected: " + err);
    err = simS.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = X, Tile = sameReg }); Check(err == null, "second point in the region ok (limit " + rl.SupplyPointMaxPerRegion + "): " + err);
    int thirdReg = regS.Tiles.First(t => t != pt && t != sameReg && stS.Tiles[t].Controller == X && !db.Terrains[stS.Tiles[t].Terrain].IsWater);
    err = simS.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = X, Tile = thirdReg }); Check(err == "region_limit", "region limit: " + err);
    int otherRegTile = -1; foreach (var rr in stS.Regions) if (rr != regS && rr.Owner == X && rr.Controller == X) { otherRegTile = rr.Tiles.First(t => stS.Tiles[t].Controller == X && !db.Terrains[stS.Tiles[t].Terrain].IsWater); break; }
    int oldMax = rl.SupplyPointMaxPerCountry; rl.SupplyPointMaxPerCountry = SupplyPointSystem.CountOf(simS, X);
    err = simS.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = X, Tile = otherRegTile }); Check(err == "country_limit", "country limit: " + err);
    rl.SupplyPointMaxPerCountry = oldMax;
    long keepMoney = cxs.Money; cxs.Money = spCost - 1;
    err = simS.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = X, Tile = otherRegTile }); Check(err == "no_money", "not enough money: " + err);
    cxs.Money = keepMoney;
    int foreignTile = Enumerable.Range(0, stS.Tiles.Length).First(t => stS.Tiles[t].Owner >= 0 && stS.Tiles[t].Owner != X && !db.Terrains[stS.Tiles[t].Terrain].IsWater);
    err = simS.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = X, Tile = foreignTile }); Check(err == "not_your_tile", "foreign tile rejected: " + err);
    int waterTile = Enumerable.Range(0, stS.Tiles.Length).FirstOrDefault(t => db.Terrains[stS.Tiles[t].Terrain].IsWater);
    if (db.Terrains[stS.Tiles[waterTile].Terrain].IsWater) { err = simS.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = X, Tile = waterTile }); Check(err == "not_your_tile", "water tile rejected: " + err); }

    // capture passes the finished point to the captor, liberation brings it back (batch item 2; CapturedHubTests has the detail)
    int enemyC = X == 0 ? 1 : 0;
    simS.Events.Clear();
    simS.SetController(pt, enemyC);
    var heldPt = simS.Cache.SupplyPointAt(pt);
    Check(heldPt != null && heldPt.Owner == enemyC && heldPt.DaysLeft == 0, "capture of the tile passes the finished point to the captor");
    Check(simS.Events.Any(e => e.Type == SimEventType.SupplyPointCaptured && e.Country == enemyC && e.Other == pt && e.Text == "captured:" + X), "capture event emitted for the log");
    simS.SetController(pt, X);
    Check(simS.Cache.SupplyPointAt(pt) != null && simS.Cache.SupplyPointAt(pt).Owner == X, "liberating the tile brings the point back to its owner");
    // removal
    int sameP = stS.SupplyPoints.First(p => p.Owner == X).Tile;   // (other countries may own points too: the AI plans and buys staging points)
    err = simS.ExecuteNow(new RemoveSupplyPointCommand { CountryIndex = enemyC, Tile = sameP }); Check(err == "no_supply_point", "others cannot remove my point: " + err);
    err = simS.ExecuteNow(new RemoveSupplyPointCommand { CountryIndex = X, Tile = sameP }); Check(err == null && simS.Cache.SupplyPointAt(sameP) == null, "own removal: " + err);
    err = simS.ExecuteNow(new RemoveSupplyPointCommand { CountryIndex = X, Tile = sameP }); Check(err == "no_supply_point", "removing twice rejected: " + err);

    // save/load with a point under construction
    cxs.Money = 100000 * Fx.One;
    err = simS.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = X, Tile = pt });
    Check(err == null, "new point for the save/load test: " + err);
    for (int i = 0; i < 5; i++) simS.Tick();
    var loadedS = SaveSystem.FromJson(SaveSystem.ToJson(stS)); var simL = new Simulation(db, loadedS);
    Check(loadedS.SupplyPoints.Count == stS.SupplyPoints.Count && simL.Cache.SupplyPointAt(pt) != null && simL.Cache.SupplyPointAt(pt).DaysLeft == rl.SupplyPointBuildDays - 5, "loaded game keeps the unfinished point (DaysLeft " + simL.Cache.SupplyPointAt(pt).DaysLeft + ")");
    for (int i = 0; i < rl.SupplyPointBuildDays + 10; i++) { simS.Tick(); simL.Tick(); }
    Check(SaveSystem.Checksum(stS) == SaveSystem.Checksum(loadedS) && simL.Cache.SupplyPointAt(pt).DaysLeft == 0, "save/load with a point under construction -> identical result, point finished");
    Check(Enumerable.Range(0, stS.Tiles.Length).All(t => simS.Cache.IsSupplied(X, t) == simL.Cache.IsSupplied(X, t)), "supply picture identical after load");

    Console.WriteLine("[AI supply points]");
    var stI = ScenarioBuilder.Build(db, sc, map); stI.SupplyPoints.Clear(); stI.NextSupplyPointId = 1; var simI = ScenarioBuilder.StartGame(db, stI, sc);   // bare map: what the AI buys itself
    stI.Countries[a].Money = 100000 * Fx.One; stI.Countries[a].PoliticalPower = 500 * Fx.One;
    stI.Countries[a].IsAI = true;
    err = simI.ExecuteNow(new DeclareWarCommand { CountryIndex = a, Target = b });
    Check(err == null, "country declares war: " + err);
    for (int i = 0; i < 25; i++) simI.Tick();
    var aiPts = stI.SupplyPoints.Where(p => p.Owner == a).ToList();
    Check(aiPts.Count > 0 && aiPts.All(p => stI.Regions[stI.Tiles[p.Tile].Region].CityTile == p.Tile), "AI at war builds supply points on city tiles of border regions: " + aiPts.Count);

    Console.WriteLine("[move onto a closed border]");
    var stM = ScenarioBuilder.Build(db, sc, map); var simM = ScenarioBuilder.StartGame(db, stM, sc);
    int tA = -1, tB = -1, n1 = -1, s0 = -1, owner = -1, neigh = -1;
    for (int t = 0; t < stM.Tiles.Length && s0 < 0; t++) {
      var T0 = stM.Tiles[t]; if (T0.Controller < 0 || db.Terrains[T0.Terrain].IsWater || !db.Terrains[T0.Terrain].Passable) continue;
      for (int d = 0; d < TileGraph.MaxDegree && s0 < 0; d++) {
        int nb = simM.Graph.Neighbor(t, d); if (nb < 0) continue;
        var T1 = stM.Tiles[nb]; if (T1.Controller < 0 || T1.Controller == T0.Controller || db.Terrains[T1.Terrain].IsWater) continue;
        if (simM.AtWar(T0.Controller, T1.Controller) || simM.Allied(T0.Controller, T1.Controller) || simM.CanEnter(T0.Controller, nb)) continue;
        for (int d2 = 0; d2 < TileGraph.MaxDegree && s0 < 0; d2++) {
          int m1 = simM.Graph.Neighbor(t, d2); if (m1 < 0 || m1 == nb || stM.Tiles[m1].Controller != T0.Controller || !simM.CanEnter(T0.Controller, m1)) continue;
          for (int d3 = 0; d3 < TileGraph.MaxDegree; d3++) {
            int m2 = simM.Graph.Neighbor(m1, d3); if (m2 < 0 || m2 == t || stM.Tiles[m2].Controller != T0.Controller || !simM.CanEnter(T0.Controller, m2) || simM.Graph.IsAdjacent(m2, nb)) continue;
            tA = t; tB = nb; n1 = m1; s0 = m2; owner = T0.Controller; neigh = T1.Controller; break;
          }
        }
      }
    }
    Check(s0 >= 0, "found a peaceful border with room to walk: " + (owner >= 0 ? stM.Countries[owner].Tag + " / " + stM.Countries[neigh].Tag : "?"));
    var cm = stM.Countries[owner];
    Check(!simM.CanEnter(owner, tB), "CanEnter unchanged: the neighbour's tile stays closed");
    var walker = simM.SpawnUnit(owner, cm.Templates[0].Id, s0);
    err = simM.ExecuteNow(new MoveUnitsCommand { CountryIndex = owner, UnitIds = new List<int> { walker.Id }, TargetTile = tB });
    Check(err == null && walker.Path.Count > 0, "order onto a foreign tile is accepted, path " + walker.Path.Count + " steps");
    int last = walker.Path.Count > 0 ? walker.Path[walker.Path.Count - 1] : -1;
    Check(walker.Path.All(t => simM.CanEnter(owner, t)) && simM.Graph.IsAdjacent(last, tB) && stM.Tiles[last].Controller == owner, "path ends on the last open tile before the border");
    for (int i = 0; i < 60 && walker.Path.Count > 0; i++) simM.Tick();
    Check(walker.Tile == last && stM.Tiles[tB].Controller == neigh && stM.Tiles[last].Controller == owner, "division stops at the border, nothing is captured");
    var edge = simM.SpawnUnit(owner, cm.Templates[0].Id, last);
    err = simM.ExecuteNow(new MoveUnitsCommand { CountryIndex = owner, UnitIds = new List<int> { edge.Id }, TargetTile = tB });
    Check(err == "no_access" && edge.Path.Count == 0, "first step closed -> no_access: " + err);
    Check(simM.Paths.FindPathToward(owner, last, tB) == null && simM.Paths.FindPathToward(owner, s0, tB) != null, "FindPathToward: null at the border, a path from inside");
    err = simM.ExecuteNow(new MoveUnitsCommand { CountryIndex = owner, UnitIds = new List<int> { edge.Id }, TargetTile = s0 });
    Check(err == null && edge.Path.Count > 0, "orders onto own land work as before: " + err);

    fails += CommanderTests.Run(db, sc, map);
    fails += FrontRulesTests.Run(db, sc, map);
    fails += StandingFrontTests.Run(db, sc, map);
    fails += RetreatTests.Run(db, sc, map);
    fails += WarAiTests.Run(db, sc, map);
    fails += WarPlanTests.Run(db, sc, map);
    fails += PeaceDealTests.Run(db, sc, map);
    fails += EconomySinkTests.Run(db, sc, map);
    fails += StackShedTests.Run(db, sc, map);
    fails += BorderPickTests.Run(db, sc, map);
    fails += OrderSupplyTests.Run(db, sc, map);
    fails += StartHubTests.Run(db, sc, map);
    fails += CapturedHubTests.Run(db, sc, map);
    fails += GeneralLimitTests.Run(db, sc, map);
    fails += PeaceStarveTests.Run(db, sc, map);
    fails += TensionTests.Run(db, sc, map);
    fails += CycleTests.Run(db, sc, map);

    Console.WriteLine("[determinism with commands + save/load]");
    ulong h1 = Run(db, sc, map), h2 = Run(db, sc, map);
    Check(h1 == h2, "same commands -> same checksum " + h1);
    var stA = ScenarioBuilder.Build(db, sc, map); var simA = ScenarioBuilder.StartGame(db, stA, sc);
    for (int i = 0; i < 303; i++) simA.Tick();   // 303: NOT a multiple of the front refresh period
    var loaded = SaveSystem.FromJson(SaveSystem.ToJson(stA)); var simB = new Simulation(db, loaded);
    for (int i = 0; i < 120; i++) { simA.Tick(); simB.Tick(); }
    Check(SaveSystem.Checksum(stA) == SaveSystem.Checksum(loaded), "save/load mid-game continues identically (fronts " + stA.Fronts.Count + ")");
    Console.WriteLine(fails == 0 ? "ALL OK" : fails + " FAILED");
    return fails;
  }
  static ulong Run(Database db, ScenarioDef sc, MapData map) {
    var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
    for (int i = 0; i < 200; i++) {
      if (i == 20) { var c = st.Countries[0]; c.Money = 50000 * Fx.One; sim.Enqueue(new SaveTemplateCommand { CountryIndex = 0, Name = "X", Battalions = Enumerable.Repeat(c.Templates[0].Battalions[0], 6).ToList() }); }
      if (i == 25) sim.Enqueue(new BuildSupplyPointCommand { CountryIndex = 0, Tile = st.Regions[st.Countries[0].CapitalRegion].CityTile });
      sim.Tick();
    }
    return SaveSystem.Checksum(st);
  }
}
