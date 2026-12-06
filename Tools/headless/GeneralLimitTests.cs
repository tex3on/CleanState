using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// General command limit (batch item 13): an army with a general keeps at most rules.commanderDivisionLimit[level - 1] divisions; assigning the general (or adding divisions to such an
// army) moves the surplus to an auto-created "Reserve" army (no front, no general), nobody is deleted and nobody moves; unassigning removes the limit; an army without a general has
// none; the AI is not limited. Called from FoundationTest.
public static class GeneralLimitTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[general command limit and the Reserve army]");
        var rules = db.Rules;
        Check(rules.CommanderDivisionLimit.Count >= rules.CommanderMaxLevel && rules.CommanderDivisionLimit[0] == 12 && rules.CommanderDivisionLimit[2] == 18 && rules.CommanderDivisionLimit[4] == 24 && GameState.CurrentVersion >= 11,
              "rules: major general (levels 1-2) 12, lieutenant general (3-4) 18, general (5) 24; save version " + GameState.CurrentVersion + " (ArmyGroup.Reserve)");

        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        var lab = st.Countries.First(c => c.Tag == "LAB"); int a = lab.Index; lab.IsAI = false; lab.AutoCover = false; st.PlayerCountry = a;
        int city = st.Regions[lab.CapitalRegion].CityTile;
        sim.ExecuteNow(new CreateGroupCommand { CountryIndex = a, Name = "Big army" });
        int g = lab.Groups.Last().Id;
        var army = new List<UnitState>();
        for (int i = 0; i < 14; i++) { var u = sim.SpawnUnit(a, lab.Templates[0].Id, city); u.Group = g; army.Add(u); }
        var gen = lab.Commanders[0]; gen.Level = 1;
        var tiles = army.Select(u => u.Tile).ToList(); int unitsBefore = st.Units.Count;
        Check(Commanders.DivisionLimit(sim, gen) == 12, "a level 1 general (major general) commands 12");
        Check(st.Units.Count(u => u.Owner == a && u.Group == g) == 14, "an army without a general has no limit: 14 divisions stay");
        sim.Events.Clear();
        string err = sim.ExecuteNow(new AssignCommanderCommand { CountryIndex = a, Commander = gen.Id, Army = g });
        Check(err == null, "assign the general: " + err);
        int kept = st.Units.Count(u => u.Owner == a && u.Group == g);
        var reserve = Commanders.ReserveOf(lab);
        Check(kept == 12 && reserve != null && reserve.Reserve && reserve.Name == "Reserve" && st.Units.Count(u => u.Owner == a && u.Group == reserve.Id) == 2, "the army is trimmed to 12; the 2 surplus divisions are in the auto-created Reserve army");
        Check(army.Take(12).All(u => u.Group == g) && army.Skip(12).All(u => u.Group == reserve.Id), "the lowest unit ids stay, the highest move");
        Check(st.Units.Count == unitsBefore && army.Select(u => u.Tile).SequenceEqual(tiles), "nobody is deleted and nobody moves (same tiles)");
        Check(sim.Events.Any(e => e.Type == SimEventType.Message && e.Country == a && e.Other == g && e.Text == "reserve:" + reserve.Id + ":2"), "the log / toast event says 2 divisions went to the Reserve army");
        Check(!st.Fronts.Any(f => f.Owner == a && (f.Group == reserve.Id || f.Directions.Any(d => d.Group == reserve.Id))) && army.Skip(12).All(u => u.Direction == 0), "the Reserve army has no front and no direction");
        Check(lab.Commanders.All(c => c.AssignedArmy != reserve.Id), "the Reserve army has no general");

        // adding divisions to an army with a general never grows it past the limit; the Reserve army is reused
        var extra = new List<UnitState>(); for (int i = 0; i < 3; i++) extra.Add(sim.SpawnUnit(a, lab.Templates[0].Id, city));
        sim.ExecuteNow(new AssignGroupCommand { CountryIndex = a, GroupId = g, UnitIds = extra.Select(u => u.Id).ToList() });
        Check(st.Units.Count(u => u.Owner == a && u.Group == g) == 12 && lab.Groups.Count(x => x.Reserve) == 1 && st.Units.Count(u => u.Owner == a && u.Group == reserve.Id) == 5, "three more divisions into the army: it stays at 12, the same Reserve army takes them (5 now)");

        // unassign removes the limit; a higher rank commands more
        sim.ExecuteNow(new UnassignCommanderCommand { CountryIndex = a, Commander = gen.Id });
        sim.ExecuteNow(new AssignGroupCommand { CountryIndex = a, GroupId = g, UnitIds = army.Skip(12).Select(u => u.Id).ToList() });
        Check(st.Units.Count(u => u.Owner == a && u.Group == g) == 14, "unassigned: the limit is gone, the army can hold 14 again");
        gen.Level = 3; sim.Events.Clear();
        Check(sim.ExecuteNow(new AssignCommanderCommand { CountryIndex = a, Commander = gen.Id, Army = g }) == null && st.Units.Count(u => u.Owner == a && u.Group == g) == 14 && !sim.Events.Any(e => e.Text != null && e.Text.StartsWith("reserve:")), "a level 3 general (lieutenant general, 18) keeps all 14: nothing moves");

        // the AI is not limited (it keeps its one army)
        var ai = st.Countries.First(c => c.IsAI && c.Alive && c.Commanders.Count > 0 && c.Index != a); sim.ExecuteNow(new CreateGroupCommand { CountryIndex = ai.Index, Name = "AI army" });
        int ag = ai.Groups.Last().Id; for (int i = 0; i < 20; i++) sim.SpawnUnit(ai.Index, ai.Templates[0].Id, st.Regions[ai.CapitalRegion].CityTile).Group = ag;
        ai.Commanders[0].Level = 1; ai.Commanders[0].AssignedArmy = 0;
        Check(sim.ExecuteNow(new AssignCommanderCommand { CountryIndex = ai.Index, Commander = ai.Commanders[0].Id, Army = ag }) == null && st.Units.Count(u => u.Owner == ai.Index && u.Group == ag) == 20 && Commanders.ReserveOf(ai) == null, "the AI's army is not trimmed (human countries only)");

        // save / load and determinism with a Reserve army
        gen.Level = 1; sim.ExecuteNow(new UnassignCommanderCommand { CountryIndex = a, Commander = gen.Id });
        Func<ulong> run = () =>
        {
            var s2 = ScenarioBuilder.Build(db, sc, map); var m2 = ScenarioBuilder.StartGame(db, s2, sc);
            var l2 = s2.Countries.First(c => c.Tag == "LAB"); l2.IsAI = false; s2.PlayerCountry = l2.Index;
            m2.ExecuteNow(new CreateGroupCommand { CountryIndex = l2.Index, Name = "Big army" }); int g2 = l2.Groups.Last().Id;
            for (int i = 0; i < 14; i++) m2.SpawnUnit(l2.Index, l2.Templates[0].Id, s2.Regions[l2.CapitalRegion].CityTile).Group = g2;
            l2.Commanders[0].Level = 1; m2.ExecuteNow(new AssignCommanderCommand { CountryIndex = l2.Index, Commander = l2.Commanders[0].Id, Army = g2 });
            for (int i = 0; i < 60; i++) m2.Tick();
            return SaveSystem.Checksum(s2);
        };
        Check(run() == run(), "the same trim and 60 days -> the same checksum");
        var st3 = ScenarioBuilder.Build(db, sc, map); var sim3 = ScenarioBuilder.StartGame(db, st3, sc);
        var l3 = st3.Countries.First(c => c.Tag == "LAB"); l3.IsAI = false; st3.PlayerCountry = l3.Index;
        sim3.ExecuteNow(new CreateGroupCommand { CountryIndex = l3.Index, Name = "Big army" }); int g3 = l3.Groups.Last().Id;
        for (int i = 0; i < 14; i++) sim3.SpawnUnit(l3.Index, l3.Templates[0].Id, st3.Regions[l3.CapitalRegion].CityTile).Group = g3;
        l3.Commanders[0].Level = 1; sim3.ExecuteNow(new AssignCommanderCommand { CountryIndex = l3.Index, Commander = l3.Commanders[0].Id, Army = g3 });
        var loaded = SaveSystem.FromJson(SaveSystem.ToJson(st3)); var simL = new Simulation(db, loaded);
        Check(Commanders.ReserveOf(loaded.Countries[l3.Index]) != null && loaded.Countries[l3.Index].Groups.Count(x => x.Reserve) == 1, "save / load keeps the Reserve flag");
        for (int i = 0; i < 40; i++) { sim3.Tick(); simL.Tick(); }
        Check(SaveSystem.Checksum(st3) == SaveSystem.Checksum(loaded), "continuing after the load gives an identical game");
        string old = SaveSystem.ToJson(st3).Replace("\"Version\":" + GameState.CurrentVersion, "\"Version\":10");
        try { SaveSystem.FromJson(old); Check(false, "a version-10 save must be rejected"); } catch (SaveVersionException) { Check(true, "a version-10 save is rejected (the save format changed: ArmyGroup.Reserve)"); }
        return fails;
    }
}
