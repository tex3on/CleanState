using System; using System.Linq; using GS.Core;
public static class Program {
  public static int Main(string[] args) {
    string data = (System.Environment.GetEnvironmentVariable("GS_DATA") ?? "Assets/StreamingAssets/Data");
    var db = DataLoader.LoadDatabase(data);
    MapData map; string scId = args.Length > 1 ? args[1] : "placeholder";
    var sc = DataLoader.LoadScenario(data, scId, out map);
    var errs = DataValidator.Validate(db, sc);
    foreach (var e in errs) Console.WriteLine("DATA ERROR: " + e);
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var st = ScenarioBuilder.Build(db, sc, map);
    var sim = ScenarioBuilder.StartGame(db, st, sc);
    Console.WriteLine("build ms " + sw.ElapsedMilliseconds + " tiles " + st.Tiles.Length + " regions " + st.Regions.Count + " units " + st.Units.Count);
    int days = args.Length > 0 ? int.Parse(args[0]) : 3650;
    int cityFell=0, wars=0, peaces=0, techs=0, focus=0, defeated=0, battles=0, buildings=0, eras=0;
    sw.Restart();
    for (int d = 0; d < days; d++) {
      sim.Tick();
      foreach (var ev in sim.Events) {
        switch (ev.Type) { case SimEventType.WarDeclared: wars++; break; case SimEventType.PeaceMade: peaces++; break; case SimEventType.TechResearched: techs++; break;
          case SimEventType.FocusCompleted: focus++; break; case SimEventType.CountryDefeated: defeated++; Console.WriteLine(st.Date+" defeated "+ev.Text); break; case SimEventType.BattleStarted: battles++; break;
          case SimEventType.BuildingCompleted: buildings++; break; case SimEventType.Message: if (ev.Text == "city_fell") cityFell++; break; case SimEventType.EraAdvanced: eras++; break; }
      }
      if (d % 365 == 364) {
        Console.WriteLine("== " + st.Date + " units " + st.Units.Count + " wars " + st.Wars.Count + " battles " + st.Battles.Count);
        foreach (var c in st.Countries.Where(x=>x.Alive)) {
          int regs = st.Regions.Count(r=>r.Owner==c.Index);
          long pop = st.Regions.Where(r=>r.Owner==c.Index).Sum(r=>r.Population);
          Console.WriteLine(string.Format("  {0} era{1} reg{2} pop{3:N0} $={4} ${5}/d pp={6} sci={7}/d cons={8}/d mil={9}/d mp={10} stab={11} techs={12} units={13}",
            c.Tag,c.Era,regs,pop,Fx.Format(c.Money),Fx.Format(c.MoneyRate,2),Fx.Format(c.PoliticalPower),Fx.Format(c.ScienceRate,2),Fx.Format(c.ConstructionRate),Fx.Format(c.MilitaryProductionRate),c.Manpower,Fx.Format(c.Stability,3),c.Techs.Count,st.Units.Count(u=>u.Owner==c.Index)));
        }
      }
    }
    Console.WriteLine("sim ms " + sw.ElapsedMilliseconds + " for " + days + " days");
    Console.WriteLine("city_fell "+cityFell+" fronts "+st.Fronts.Count+" directions "+st.Fronts.Sum(f=>f.Directions.Count)+" main "+st.Fronts.Sum(f=>f.Directions.Count(d=>d.Main))+" attackDirs "+st.Fronts.Sum(f=>f.Directions.Count(d=>d.Mode==1)));
    Console.WriteLine("wars "+wars+" peaces "+peaces+" techs "+techs+" focus "+focus+" defeated "+defeated+" battles "+battles+" buildings "+buildings+" eras "+eras);
    // determinism: rerun 400 days twice and compare checksums, plus save/load roundtrip continuing
    ulong h1 = RunHash(db, sc, map, 400), h2 = RunHash(db, sc, map, 400);
    Console.WriteLine("determinism " + (h1 == h2 ? "OK" : "FAIL") + " " + h1);
    var st2 = ScenarioBuilder.Build(db, sc, map); var sim2 = ScenarioBuilder.StartGame(db, st2, sc);
    for (int i=0;i<200;i++) sim2.Tick();
    var json = SaveSystem.ToJson(st2);
    var loaded = SaveSystem.FromJson(json);
    var sim3 = new Simulation(db, loaded);
    for (int i=0;i<200;i++) { sim2.Tick(); sim3.Tick(); }
    Console.WriteLine("save/load continue " + (SaveSystem.Checksum(st2)==SaveSystem.Checksum(loaded) ? "OK" : "FAIL") + " size " + json.Length/1024 + "KB");
    return errs.Count == 0 && h1 == h2 ? 0 : 1;
  }
  static ulong RunHash(Database db, ScenarioDef sc, MapData map, int days) {
    var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
    for (int i=0;i<days;i++) sim.Tick();
    return SaveSystem.Checksum(st);
  }
}
