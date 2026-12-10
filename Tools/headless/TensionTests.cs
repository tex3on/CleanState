using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// World tension (week 1 batch, item 3): every cause moves the value by its rules weight and is logged; decay only without war; the thresholds
// 25 / 50 / 75 / 100 emit one log event when crossed (up and down); clamped to 0..100; the value and the cause list survive save / load;
// two runs give the same value. Called from FoundationTest.
public static class TensionTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }
    static long W(double v) { return Fx.FromDouble(v); }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[world tension]");
        var r = db.Rules;
        Check(GameState.CurrentVersion >= 13, "save version " + GameState.CurrentVersion + " (GameState.Tension, TensionLog, TensionCalm)");
        Check(r.TensionWarDeclared > 0 && r.TensionRegionTransferred > 0 && r.TensionCapitalCaptured > 0 && r.TensionCapitulation > 0 && r.TensionFoodDeficitRegion > 0 && r.TensionPeace > 0 && r.TensionDecayPerDay > 0,
              "weights from rules.json: war " + r.TensionWarDeclared + ", region " + r.TensionRegionTransferred + ", capital " + r.TensionCapitalCaptured + ", capitulation " + r.TensionCapitulation + ", food " + r.TensionFoodDeficitRegion + ", peace -" + r.TensionPeace + ", decay -" + r.TensionDecayPerDay + "/day");

        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        Check(st.Tension == 0 && st.TensionLog.Count == 0, "a new game starts at 0 with no causes");

        // pick two neighbours that may fight
        int a = -1, b = -1;
        foreach (var l in st.Links) { int oa = st.Regions[l.A].Owner, ob = st.Regions[l.B].Owner; if (oa >= 0 && ob >= 0 && oa != ob && !st.Countries[oa].CannotDeclareWar && !sim.Allied(oa, ob) && !sim.AtWar(oa, ob)) { a = oa; b = ob; break; } }
        st.Countries[a].PoliticalPower = 500 * Fx.One;

        // 1. war declared (a command between ticks: counted at once)
        long t0 = st.Tension;
        string err = sim.ExecuteNow(new DeclareWarCommand { CountryIndex = a, Target = b });
        var last = st.TensionLog.LastOrDefault();
        Check(err == null && st.Tension - t0 == W(r.TensionWarDeclared) && last != null && last.Key == "tension_cause_war" && last.A == a && last.B == b,
              "war declared between ticks: +" + Fx.Format(st.Tension - t0, 1) + ", cause " + (last != null ? last.Key : "none") + " (" + st.Countries[a].Tag + " -> " + st.Countries[b].Tag + ")");
        int joined = sim.Events.Count(e => e.Type == SimEventType.WarDeclared && e.Text != null && e.Text.StartsWith("joined:"));
        Check(st.TensionLog.Count(c => c.Key == "tension_cause_war") == 1, "allies joining (" + joined + " events) do not count as new wars");
        // the next tick does not count it again
        long t1 = st.Tension; int logN = st.TensionLog.Count;
        sim.Tick();
        Check(st.TensionLog.Count(c => c.Key == "tension_cause_war") == 1, "the declaration is not counted a second time by the next tick (tension " + Fx.Format(t1, 1) + " -> " + Fx.Format(st.Tension, 1) + ")");

        // 2. capital captured: an enemy takes the capital city tile
        int capReg = st.Countries[b].CapitalRegion, capTile = st.Regions[capReg].CityTile;
        long t2 = st.Tension;
        sim.SetController(capTile, a); TensionSystem.Consume(sim);
        Check(st.Tension - t2 == W(r.TensionCapitalCaptured) && st.TensionLog.Last().Key == "tension_cause_capital" && st.TensionLog.Last().B == b, "capital captured: +" + Fx.Format(st.Tension - t2, 1));
        long t2b = st.Tension;
        sim.SetController(capTile, b); TensionSystem.Consume(sim);
        Check(st.Tension == t2b, "the owner taking its capital back adds nothing");

        // 3. region changes owner, 4. capitulation, 5. peace (events as the systems emit them)
        long t3 = st.Tension;
        sim.Emit(SimEventType.RegionOwnerChanged, a, 0, st.Regions[0].Id); TensionSystem.Consume(sim);
        Check(st.Tension - t3 == W(r.TensionRegionTransferred) && st.TensionLog.Last().Key == "tension_cause_region", "region annexed / transferred: +" + Fx.Format(st.Tension - t3, 1));
        long t4 = st.Tension;
        sim.Emit(SimEventType.CountryDefeated, b, -1, st.Countries[b].Tag); TensionSystem.Consume(sim);
        Check(st.Tension - t4 == W(r.TensionCapitulation) && st.TensionLog.Last().Key == "tension_cause_capitulation", "capitulation: +" + Fx.Format(st.Tension - t4, 1));
        long t5 = st.Tension;
        sim.Emit(SimEventType.PeaceMade, a, b, "deal"); TensionSystem.Consume(sim);
        Check(t5 - st.Tension == W(r.TensionPeace) && st.TensionLog.Last().Key == "tension_cause_peace", "peace deal signed: -" + Fx.Format(t5 - st.Tension, 1));
        long t5b = st.Tension;
        sim.Emit(SimEventType.PeaceMade, a, b, "war_over"); TensionSystem.Consume(sim);
        Check(st.Tension == t5b, "a war that ends because one side is gone is not a signed peace");
        Check(st.TensionLog.Count <= TensionSystem.LogSize, "the cause list keeps at most " + TensionSystem.LogSize + " entries (" + st.TensionLog.Count + ")");

        // 6. thresholds: one event per crossing, up and down; clamp 0..100
        st.Tension = 24 * Fx.One + 900; int before = sim.Events.Count;
        TensionSystem.Change(sim, Fx.One);
        Check(sim.Events.Skip(before).Count(e => e.Type == SimEventType.Message && e.Text == "tension:up:25") == 1, "crossing 25 upwards emits tension:up:25 once");
        before = sim.Events.Count; TensionSystem.Change(sim, 0);
        Check(sim.Events.Count == before, "no event while it stays above 25");
        before = sim.Events.Count; TensionSystem.Change(sim, -2 * Fx.One);
        Check(sim.Events.Skip(before).Count(e => e.Text == "tension:down:25") == 1, "falling below 25 emits tension:down:25");
        before = sim.Events.Count; st.Tension = 10 * Fx.One; TensionSystem.Change(sim, 200 * Fx.One);
        Check(st.Tension == TensionSystem.Max && sim.Events.Skip(before).Count(e => e.Text != null && e.Text.StartsWith("tension:up:")) == 4, "a jump past 100 is clamped to 100 and emits 25, 50, 75 and 100");
        TensionSystem.Change(sim, -500 * Fx.One);
        Check(st.Tension == 0, "it never goes below 0");

        // 7. food: regions short of food add a little on the 1st of a month
        var st2 = ScenarioBuilder.Build(db, sc, map); var sim2 = ScenarioBuilder.StartGame(db, st2, sc);
        foreach (var reg in st2.Regions.Take(3)) { reg.FoodFx = 0; if (reg.Population < 1000000) reg.Population = 1000000; }
        int shortN = TensionSystem.FoodShortRegions(sim2);
        while (st2.Date.Day != 1) sim2.Tick();
        foreach (var reg in st2.Regions.Take(3)) reg.FoodFx = 0;
        shortN = TensionSystem.FoodShortRegions(sim2);
        long f0 = st2.Tension; int foodBefore = st2.TensionLog.Count(c => c.Key == "tension_cause_food");
        st2.Wars.Clear();
        sim2.Tick();
        var food = st2.TensionLog.LastOrDefault(c => c.Key == "tension_cause_food");
        Check(shortN >= 3 && food != null && st2.TensionLog.Count(c => c.Key == "tension_cause_food") == foodBefore + 1 && food.Amount > 0, "food deficit on the 1st of a month: " + (food != null ? food.A + " regions, +" + Fx.Format(food.Amount, 2) : "no cause"));

        // 8. decay: only while the world has no war
        var st3 = ScenarioBuilder.Build(db, sc, map); var sim3 = ScenarioBuilder.StartGame(db, st3, sc);
        foreach (var c in st3.Countries) c.IsAI = false;                                       // nobody declares a war in this check
        while (st3.Date.Day == 1 || st3.Date.NextDay().Day == 1) sim3.Tick();                 // not the 1st of a month (no food / calm lines)
        st3.Wars.Clear(); st3.Tension = 40 * Fx.One;
        sim3.Tick();
        bool noWar = st3.Wars.Count == 0;
        Check(!noWar || st3.Tension == 40 * Fx.One - W(r.TensionDecayPerDay), "one day without war: -" + Fx.Format(40 * Fx.One - st3.Tension, 3) + " (rule " + r.TensionDecayPerDay + ")");
        int wa = -1, wb = -1;
        foreach (var l in st3.Links) { int oa = st3.Regions[l.A].Owner, ob = st3.Regions[l.B].Owner; if (oa >= 0 && ob >= 0 && oa != ob && !st3.Countries[oa].CannotDeclareWar && !sim3.Allied(oa, ob)) { wa = oa; wb = ob; break; } }
        st3.Countries[wa].PoliticalPower = 500 * Fx.One;
        sim3.ExecuteNow(new DeclareWarCommand { CountryIndex = wa, Target = wb });
        if (st3.Date.Day == 1 || st3.Date.NextDay().Day == 1) { sim3.Tick(); sim3.Tick(); }
        long d0 = st3.Tension; sim3.Tick();
        Check(st3.Wars.Count > 0 && st3.Tension >= d0, "no decay while a war is on (" + Fx.Format(d0, 2) + " -> " + Fx.Format(st3.Tension, 2) + ")");

        // 9. save / load keeps the value and the causes; 10. determinism over 3 AI years
        var sim4 = ScenarioBuilder.StartGame(db, ScenarioBuilder.Build(db, sc, map), sc);
        for (int i = 0; i < 1095; i++) sim4.Tick();
        var json = SaveSystem.ToJson(sim4.State); var loaded = SaveSystem.FromJson(json);
        Check(loaded.Tension == sim4.State.Tension && loaded.TensionLog.Count == sim4.State.TensionLog.Count && SaveSystem.Checksum(loaded) == SaveSystem.Checksum(sim4.State),
              "save / load: tension " + Fx.Format(loaded.Tension, 1) + ", " + loaded.TensionLog.Count + " causes, same checksum");
        var sim5 = new Simulation(db, loaded);
        for (int i = 0; i < 200; i++) { sim4.Tick(); sim5.Tick(); }
        Check(sim4.State.Tension == sim5.State.Tension && SaveSystem.Checksum(sim4.State) == SaveSystem.Checksum(sim5.State), "a loaded game continues with the same tension (" + Fx.Format(sim5.State.Tension, 1) + ")");
        var sim6 = ScenarioBuilder.StartGame(db, ScenarioBuilder.Build(db, sc, map), sc);
        for (int i = 0; i < 1295; i++) sim6.Tick();
        Check(sim6.State.Tension == sim4.State.Tension && sim6.State.TensionLog.Count == sim4.State.TensionLog.Count, "two runs of the same seed: the same tension after " + 1295 + " days (" + Fx.Format(sim6.State.Tension, 1) + ")");
        Check(sim4.State.Tension > 0 || sim4.State.TensionLog.Count > 0, "an all-AI world moves the tension in 3.5 years (" + Fx.Format(sim4.State.Tension, 1) + ", last cause " + (sim4.State.TensionLog.Count > 0 ? sim4.State.TensionLog.Last().Key : "none") + ")");
        return fails;
    }

}
