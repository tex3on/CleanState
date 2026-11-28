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
    st.Countries[a].IsAI = false; st.Countries[b].IsAI = false;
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
      sim.Tick();
    }
    return SaveSystem.Checksum(st);
  }
}
