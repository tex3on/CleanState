using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// Commanders, training and reinforcement (core only). Called from FoundationTest before the determinism section.
// Every scenario runs on a clone of one prepared state (SaveSystem round trip), so variants differ ONLY in the thing under test.
public static class CommanderTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    sealed class World
    {
        public GameState St; public Simulation Sim;
        public int A, B, TileA, TileB;          // two countries and two adjacent land tiles they control
        public int AtkId1, AtkId2, DefId;       // divisions: two of A on TileA, one of B on TileB
        public CountryState CA { get { return St.Countries[A]; } }
        public CountryState CB { get { return St.Countries[B]; } }
        public UnitState U(int id) { return Sim.Cache.UnitById[id]; }
    }

    static World meta;   // layout of the prepared duel, copied into every clone

    static World Load(Database db, string json)
    {
        var w = new World(); w.St = SaveSystem.FromJson(json); w.Sim = new Simulation(db, w.St);
        if (meta != null) { w.A = meta.A; w.B = meta.B; w.TileA = meta.TileA; w.TileB = meta.TileB; w.AtkId1 = meta.AtkId1; w.AtkId2 = meta.AtkId2; w.DefId = meta.DefId; }   // the duel layout is not part of the saved state
        return w;
    }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        var rules = db.Rules;
        string err;

        // ---------------------------------------------------------------- data
        Console.WriteLine("[commanders: data + generation]");
        Check(db.Traits.Count >= 6, "traits.json: " + db.Traits.Count + " traits (" + string.Join(", ", db.Traits.Select(t => t.Id)) + ")");
        Check(db.CommanderNames.Count > 0 && db.CommanderNames.All(n => n.StartsWith("Commander ")), "name pool is neutral placeholders (" + db.CommanderNames.Count + ")");
        var st0 = ScenarioBuilder.Build(db, sc, map); var sim0 = ScenarioBuilder.StartGame(db, st0, sc);
        bool counts = true, valid = true, names = true;
        foreach (var c in st0.Countries)
        {
            int regions = st0.Regions.Count(r => r.Owner == c.Index);
            int want = c.Alive ? rules.CommanderBaseCount + regions / rules.CommanderRegionsPerExtra : 0;
            if (c.Commanders.Count != want) { counts = false; Console.WriteLine("    " + c.Tag + ": " + c.Commanders.Count + " commanders, expected " + want); }
            foreach (var m in c.Commanders)
            {
                if (m.Owner != c.Index || m.Level < 1 || m.Level > rules.CommanderMaxLevel || m.Traits.Count > Commanders.MaxTraits(m.Level) ||
                    m.Traits.Distinct().Count() != m.Traits.Count || m.Traits.Any(t => !db.TraitById.ContainsKey(t)) || m.AssignedArmy != 0) valid = false;
                if (!db.CommanderNames.Contains(m.Name)) names = false;
            }
            if (c.Commanders.Select(m => m.Id).Distinct().Count() != c.Commanders.Count) valid = false;
        }
        Check(counts, "commander count = " + rules.CommanderBaseCount + " + 1 per " + rules.CommanderRegionsPerExtra + " regions, for every country");
        Check(valid, "levels 1-" + rules.CommanderMaxLevel + ", at most 2 traits (1 below level 3), no duplicate traits, unique ids, nobody assigned at the start");
        Check(names, "names come from the data pool");
        int total = st0.Countries.Sum(c => c.Commanders.Count);
        int withTraits = st0.Countries.Sum(c => c.Commanders.Count(m => m.Traits.Count > 0)), higher = st0.Countries.Sum(c => c.Commanders.Count(m => m.Level > 1));
        Console.WriteLine("  " + total + " commanders: " + withTraits + " with traits, " + higher + " above level 1, " + db.Traits.Count(t => st0.Countries.Any(c => c.Commanders.Any(m => m.Traits.Contains(t.Id)))) + " of " + db.Traits.Count + " traits in use");
        Check(withTraits > 0 && higher > 0, "generation produces a spread of levels and traits");
        var st0b = ScenarioBuilder.Build(db, sc, map);
        Check(SaveSystem.ToJson(st0b).Length > 0 && Describe(st0) == Describe(st0b), "generation is deterministic (two builds, same commanders)");
        var scAlt = sc; ulong seed0 = scAlt.Seed; scAlt.Seed = seed0 + 1;
        var stSeed = ScenarioBuilder.Build(db, scAlt, map); scAlt.Seed = seed0;
        Check(Describe(stSeed) != Describe(st0), "another scenario seed gives other commanders");

        // ---------------------------------------------------------------- assignment
        Console.WriteLine("[commanders: assign / unassign validation]");
        int a = sim0.Cache.CountryByTag["LAT"], b = sim0.Cache.CountryByTag["LAB"];
        var ca = st0.Countries[a]; var cb = st0.Countries[b];
        err = sim0.ExecuteNow(new CreateGroupCommand { CountryIndex = a, Name = "First army" }); Check(err == null, "group 1 created");
        err = sim0.ExecuteNow(new CreateGroupCommand { CountryIndex = a, Name = "Second army" }); Check(err == null, "group 2 created");
        int g1 = ca.Groups[0].Id, g2 = ca.Groups[1].Id;
        int m1 = ca.Commanders[0].Id, m2 = ca.Commanders[1].Id;
        err = sim0.ExecuteNow(new AssignCommanderCommand { CountryIndex = a, Commander = 9999, Army = g1 }); Check(err == "unknown_commander", "unknown commander: " + err);
        err = sim0.ExecuteNow(new AssignCommanderCommand { CountryIndex = a, Commander = m1, Army = 9999 }); Check(err == "unknown_group", "unknown army: " + err);
        err = sim0.ExecuteNow(new AssignCommanderCommand { CountryIndex = a, Commander = m1, Army = 0 }); Check(err == "unknown_group", "army 0 is not an army: " + err);
        err = sim0.ExecuteNow(new AssignCommanderCommand { CountryIndex = b, Commander = m1, Army = g1 });
        Check(err == "unknown_group" && ca.Commanders[0].AssignedArmy == 0, "another country cannot use my army: " + err);
        cb.Groups.Add(new ArmyGroup { Id = g1, Name = "foreign" });   // same group id in country B: the commander id still has to be B's own
        err = sim0.ExecuteNow(new AssignCommanderCommand { CountryIndex = b, Commander = 9999, Army = g1 }); Check(err == "unknown_commander", "commander of another country is invisible: " + err);
        cb.Groups.Clear();
        err = sim0.ExecuteNow(new AssignCommanderCommand { CountryIndex = a, Commander = m1, Army = g1 }); Check(err == null && Commanders.OfArmy(ca, g1).Id == m1, "assign: " + err);
        err = sim0.ExecuteNow(new AssignCommanderCommand { CountryIndex = a, Commander = m1, Army = g1 }); Check(err == "already_assigned", "same assignment twice: " + err);
        err = sim0.ExecuteNow(new AssignCommanderCommand { CountryIndex = a, Commander = m2, Army = g1 }); Check(err == "army_has_commander", "army already led: " + err);
        err = sim0.ExecuteNow(new AssignCommanderCommand { CountryIndex = a, Commander = m1, Army = g2 }); Check(err == null && ca.Commanders[0].AssignedArmy == g2 && Commanders.OfArmy(ca, g1) == null, "a commander moves to another army: " + err);
        err = sim0.ExecuteNow(new UnassignCommanderCommand { CountryIndex = a, Commander = 9999 }); Check(err == "unknown_commander", "unassign unknown: " + err);
        err = sim0.ExecuteNow(new UnassignCommanderCommand { CountryIndex = a, Commander = m2 }); Check(err == "not_assigned", "unassign a free commander: " + err);
        err = sim0.ExecuteNow(new UnassignCommanderCommand { CountryIndex = a, Commander = m1 }); Check(err == null && ca.Commanders[0].AssignedArmy == 0, "unassign: " + err);
        sim0.ExecuteNow(new AssignCommanderCommand { CountryIndex = a, Commander = m1, Army = g2 });
        err = sim0.ExecuteNow(new DeleteGroupCommand { CountryIndex = a, GroupId = g2 });
        Check(err == null && ca.Commanders[0].AssignedArmy == 0, "deleting the army frees its commander");

        // ---------------------------------------------------------------- a controlled duel
        Console.WriteLine("[commanders: trait modifiers change a combat outcome]");
        var wb = BuildDuel(db, sc, map);
        Check(wb != null, "duel set up: " + (wb == null ? "?" : wb.St.Countries[wb.A].Tag + " attacks " + wb.St.Countries[wb.B].Tag));
        if (wb == null) return fails;
        meta = wb;
        string baseJson = SaveSystem.ToJson(wb.St);
        const int Days = 3;   // short: while the battle surely runs in every variant (a longer run is confounded by who recovers for how many days afterwards)
        var none = Duel(db, baseJson, Days, null, null);
        var lvl1 = Duel(db, baseJson, Days, new Lead { Level = 1 }, null);
        var aggr = Duel(db, baseJson, Days, new Lead { Level = 1, Traits = new[] { "trait_aggressive" } }, null);
        var aggr5 = Duel(db, baseJson, Days, new Lead { Level = 5, Traits = new[] { "trait_aggressive" } }, null);
        var defd = Duel(db, baseJson, Days, null, new Lead { Level = 1, Traits = new[] { "trait_defender" } });
        var cautious = Duel(db, baseJson, Days, null, new Lead { Level = 1, Traits = new[] { "trait_cautious" } });
        Console.WriteLine("  defender strength after " + Days + " days: none " + Fx.Format(none.DefStrength, 2) + " | lvl1 " + Fx.Format(lvl1.DefStrength, 2) + " | aggressive " + Fx.Format(aggr.DefStrength, 2) + " | aggressive L5 " + Fx.Format(aggr5.DefStrength, 2));
        Console.WriteLine("  attacker strength: none " + Fx.Format(none.AtkStrength, 2) + " | defender-trait " + Fx.Format(defd.AtkStrength, 2) + " | cautious " + Fx.Format(cautious.AtkStrength, 2));
        Check(none.Battle && none.DefStrength < 100 * Fx.One && none.Days == Days, "the duel is a real battle with damage (" + none.Days + " battle days, defender " + Fx.Format(none.DefStrength, 2) + ")");
        Check(lvl1.DefStrength < none.DefStrength, "a trait-less level 1 commander already adds his level bonus (attack +" + Fx.Format(rules.CommanderLevelBonus == 0 ? 0 : Fx.FromDouble(rules.CommanderLevelBonus) * 100, 0) + " %)");
        Check(aggr.DefStrength < lvl1.DefStrength, "Aggressive hurts the enemy more than a plain commander");
        Check(aggr5.DefStrength < aggr.DefStrength, "level 5 multiplies the trait: more damage than level 1");
        Check(defd.AtkStrength < none.AtkStrength, "Defender trait on the defending side: his division hits back harder (defence is the defender's damage in this combat model), attackers keep " + Fx.Format(defd.AtkStrength, 2) + " vs " + Fx.Format(none.AtkStrength, 2));
        Check(cautious.AtkStrength < none.AtkStrength, "Cautious (+defense) also raises the defender's counter-damage");
        var xpRun = Duel(db, baseJson, 30, new Lead { Level = 1 }, null);
        // the same numbers straight from the channels
        var cm = new CommanderState { Id = 1, Owner = wb.A, Level = 3, Traits = new List<string> { "trait_aggressive", "trait_logistician" } };
        var mods = Commanders.ModsOf(wb.Sim, cm);
        long scale = Fx.One + Fx.FromDouble(rules.CommanderTraitLevelScale) * 2;
        long wantAtk = Fx.FromDouble(rules.CommanderLevelBonus) * 3 + Fx.Mul(db.TraitById["trait_aggressive"].AttackFx, scale);
        Check(mods.Attack == wantAtk && mods.Defense == Fx.FromDouble(rules.CommanderLevelBonus) * 3 + Fx.Mul(db.TraitById["trait_aggressive"].DefenseFx, scale),
              "ModsOf: attack " + mods.Attack + " (= level bonus + trait x " + scale + "/1000), defense " + mods.Defense + ", org " + mods.OrgRecovery + ", supply " + mods.SupplyEfficiency);
        Check(Commanders.ModsOf(wb.Sim, null).Attack == 0 && Commanders.ModsFor(wb.Sim, wb.U(wb.AtkId1)).Attack == 0, "no commander -> no bonus");

        // ---------------------------------------------------------------- other modifiers on the daily systems
        Console.WriteLine("[commanders: org recovery, dig-in speed, supply efficiency]");
        var org0 = Idle(db, baseJson, 8, null, w => { var u = w.U(w.AtkId2); u.Organization = 10 * Fx.One; });
        var orgL = Idle(db, baseJson, 8, new Lead { Level = 1, Traits = new[] { "trait_logistician" } }, w => { var u = w.U(w.AtkId2); u.Organization = 10 * Fx.One; });
        Check(orgL.Organization > org0.Organization, "Logistician recovers organization faster: " + Fx.Format(org0.Organization, 2) + " -> " + Fx.Format(orgL.Organization, 2));
        var tr0 = Idle(db, baseJson, 20, null, null);
        var trE = Idle(db, baseJson, 20, new Lead { Level = 1, Traits = new[] { "trait_trench_engineer" } }, null);
        Check(trE.Trench > tr0.Trench, "Trench Engineer digs in faster: " + Fx.Format(tr0.Trench, 3) + " -> " + Fx.Format(trE.Trench, 3));
        // out of supply: a division far inside foreign land
        var far0 = Idle(db, baseJson, 10, null, w => { PlaceFar(w); });
        var farL = Idle(db, baseJson, 10, new Lead { Level = 1, Traits = new[] { "trait_logistician" } }, w => { PlaceFar(w); });
        Check(!far0.Supplied && far0.Strength < 100 * Fx.One, "control: the division far from home is out of supply and bleeds (" + Fx.Format(far0.Strength, 2) + ")");
        Check(farL.Strength > far0.Strength && farL.Organization >= far0.Organization, "Logistician cuts out-of-supply attrition: strength " + Fx.Format(far0.Strength, 2) + " -> " + Fx.Format(farL.Strength, 2));

        // ---------------------------------------------------------------- xp / levels
        Console.WriteLine("[commanders: xp and levels]");
        Check(xpRun.Days >= 2 && xpRun.CmdXp == xpRun.Days * Fx.FromDouble(rules.CommanderXpPerBattleDay), "XP once per battle day, not per division (2 divisions fight): " + Fx.Format(xpRun.CmdXp, 1) + " XP for " + xpRun.Days + " battle days");
        Check(lvl1.CmdXp == lvl1.Days * Fx.FromDouble(rules.CommanderXpPerBattleDay) && lvl1.Days == Days, "XP is the same however many divisions fight (" + Fx.Format(lvl1.CmdXp, 1) + " after " + Days + " days)");
        Check(none.CmdXp == 0, "no commander, nobody earns XP");
        var xw = Load(db, baseJson);
        var xc = xw.CA.Commanders[0]; xc.Level = 1; xc.Xp = 0; xc.Traits.Clear();
        long before = xc.Xp;
        Commanders.AddXp(xw.Sim, xc, Fx.FromDouble(rules.CommanderXpLevels[0]) - 1); Check(xc.Level == 1, "one XP short of level 2 -> still level 1");
        Commanders.AddXp(xw.Sim, xc, 1); Check(xc.Level == 2 && xc.Traits.Count == 0, "level 2 (no new trait yet)");
        Commanders.AddXp(xw.Sim, xc, Fx.FromDouble(rules.CommanderXpLevels[1])); Check(xc.Level == 3 && xc.Traits.Count == 1, "level 3 teaches a trait: " + string.Join(",", xc.Traits));
        Check(xw.Sim.Events.Any(e => e.Type == SimEventType.CommanderLevelUp && e.Country == xw.A && e.Other == xc.Id && e.Text == "3"), "level-up event emitted");
        Commanders.AddXp(xw.Sim, xc, Fx.FromDouble(100000)); Check(xc.Level == rules.CommanderMaxLevel && xc.Traits.Count == 2 && xc.Traits.Distinct().Count() == 2, "capped at level " + rules.CommanderMaxLevel + " with 2 distinct traits");

        // ---------------------------------------------------------------- training
        Console.WriteLine("[training: validation, cost, movement block, cancel]");
        var tw = Load(db, baseJson); var tc = tw.CA; var tsim = tw.Sim;
        tc.Money = 10000 * Fx.One; tc.Manpower = 1000000;
        var tu = tsim.SpawnUnit(tw.A, tc.Templates[0].Id, CityTile(tw));
        int home = tu.Tile; int step = -1;
        for (int d = 0; d < TileGraph.MaxDegree && step < 0; d++) { int nb = tsim.Graph.Neighbor(home, d); if (nb >= 0 && tw.St.Tiles[nb].Controller == tw.A && tsim.CanEnter(tw.A, nb)) step = nb; }
        Check(step >= 0, "found an own tile to walk to");
        tsim.Tick();   // fills the supply picture
        err = tsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id }, Days = 1 }); Check(err == "bad_days", "too short: " + err);
        err = tsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id }, Days = 1000 }); Check(err == "bad_days", "too long: " + err);
        err = tsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = tw.A, UnitIds = new List<int>(), Days = 10 }); Check(err == "no_units", "nothing selected: " + err);
        err = tsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = tw.B, UnitIds = new List<int> { tu.Id }, Days = 10 }); Check(err == "unknown_unit", "not my division: " + err);
        var abroad = tsim.SpawnUnit(tw.A, tc.Templates[0].Id, tw.TileB);
        err = tsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = tw.A, UnitIds = new List<int> { abroad.Id }, Days = 10 }); Check(err == "not_on_own_tile", "division on foreign land: " + err);
        tsim.DestroyUnit(abroad);
        long moneyBefore = tc.Money; long peopleBefore = tc.Manpower;
        tc.Money = 0; err = tsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id }, Days = 10 }); Check(err == "no_money", "no money: " + err); tc.Money = moneyBefore;
        tc.Manpower = 0; err = tsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id }, Days = 10 }); Check(err == "no_manpower", "no manpower: " + err); tc.Manpower = peopleBefore;
        tu.Experience = Fx.FromDouble(rules.TrainingExperienceCap);
        err = tsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id }, Days = 10 }); Check(err == "fully_trained", "already at the training cap: " + err);
        tu.Experience = 0;
        tu.Path = new List<int> { step };   // an order that must be dropped
        err = tsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id }, Days = 10 });
        Check(err == null && tu.TrainingDays == 10 && tu.Path.Count == 0, "training started for 10 days, its movement order is dropped: " + err);
        err = tsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id }, Days = 10 }); Check(err == "already_training", "second order: " + err);
        err = tsim.ExecuteNow(new MoveUnitsCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id }, TargetTile = step }); Check(err == "training" && tu.Path.Count == 0, "move order refused while training: " + err);
        var free = tsim.SpawnUnit(tw.A, tc.Templates[0].Id, home);
        err = tsim.ExecuteNow(new MoveUnitsCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id, free.Id }, TargetTile = step });
        Check(err == null && tu.Path.Count == 0 && free.Path.Count > 0, "a mixed selection moves only the division that is not training");
        tu.Path = new List<int> { step }; tu.MoveProgress = 0;   // simulate any other source of orders (front auto-orders, AI): the movement system must still hold it
        for (int i = 0; i < 4; i++) tsim.Tick();
        Check(tu.Tile == home && tu.TrainingDays == 6, "a training division does not move (path kept, " + tu.TrainingDays + " days left)");
        Check(tu.Experience == 4 * Fx.Mul(Fx.FromDouble(rules.TrainingExperiencePerDay), Fx.One + tc.Mod(Modifiers.ExperienceGain)), "4 days of drill: experience " + Fx.Format(tu.Experience, 1));
        err = tsim.ExecuteNow(new CancelTrainingCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id } });
        long kept = tu.Experience;
        Check(err == null && tu.TrainingDays == 0 && kept > 0, "cancelled, earned experience is kept (" + Fx.Format(kept, 1) + ")");
        err = tsim.ExecuteNow(new CancelTrainingCommand { CountryIndex = tw.A, UnitIds = new List<int> { tu.Id } }); Check(err == "not_training", "cancel twice: " + err);
        err = tsim.ExecuteNow(new CancelTrainingCommand { CountryIndex = tw.B, UnitIds = new List<int> { tu.Id } }); Check(err == "unknown_unit", "cannot cancel the enemy's training: " + err);
        for (int i = 0; i < 12 && tu.Tile == home; i++) tsim.Tick();
        Check(tu.Tile == step, "after the cancel the waiting order is carried out");
        // full course: experience rises, never above the cap, ends by itself
        var fw = Load(db, baseJson); var fsim = fw.Sim; var fc = fw.CA; fc.Money = 10000 * Fx.One; fc.Manpower = 1000000;
        var fu = fsim.SpawnUnit(fw.A, fc.Templates[0].Id, CityTile(fw)); fsim.Tick();
        err = fsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = fw.A, UnitIds = new List<int> { fu.Id }, Days = 20 });
        for (int i = 0; i < 25; i++) fsim.Tick();
        long expect = 20 * Fx.Mul(Fx.FromDouble(rules.TrainingExperiencePerDay), Fx.One + fc.Mod(Modifiers.ExperienceGain));
        Check(err == null && fu.TrainingDays == 0 && fu.Experience == Math.Min(expect, Fx.FromDouble(rules.TrainingExperienceCap)), "20-day course: " + Fx.Format(fu.Experience, 1) + " experience (" + Fx.Format(expect, 1) + " expected), finished by itself");
        var cw = Load(db, baseJson); var csim = cw.Sim; cw.CA.Money = 10000 * Fx.One; cw.CA.Manpower = 1000000;
        var cu = csim.SpawnUnit(cw.A, cw.CA.Templates[0].Id, CityTile(cw)); csim.Tick(); cu.Experience = Fx.FromDouble(rules.TrainingExperienceCap) - 300;
        csim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = cw.A, UnitIds = new List<int> { cu.Id }, Days = 90 });
        for (int i = 0; i < 10; i++) csim.Tick();
        Check(cu.Experience == Fx.FromDouble(rules.TrainingExperienceCap) && cu.TrainingDays == 0, "training stops at the cap (" + Fx.Format(cu.Experience, 1) + " of " + rules.ExperienceMax + ")");
        // the daily bill, measured on the system alone (a full tick also adds the day's income)
        var bw = Load(db, baseJson); var bsim = bw.Sim; bw.CA.Money = 10000 * Fx.One; bw.CA.Manpower = 1000000;
        var bu = bsim.SpawnUnit(bw.A, bw.CA.Templates[0].Id, CityTile(bw)); bsim.Tick();
        bsim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = bw.A, UnitIds = new List<int> { bu.Id }, Days = 30 });
        long m0 = bw.CA.Money, p0 = bw.CA.Manpower;
        new TrainingSystem().Tick(bsim);
        Check(m0 - bw.CA.Money == Fx.FromDouble(rules.TrainingMoneyPerDay) && p0 - bw.CA.Manpower == rules.TrainingManpowerPerDay && bu.TrainingDays == 29,
              "one training day costs " + Fx.Format(m0 - bw.CA.Money, 1) + " money and " + (p0 - bw.CA.Manpower) + " manpower per division");
        bw.CA.Money = 0; new TrainingSystem().Tick(bsim);
        Check(bu.TrainingDays == 29 && bw.CA.Money == 0, "no money: the day is skipped, the course is kept (" + bu.TrainingDays + " days left)");
        bw.CA.Money = 10000 * Fx.One; bw.CA.Manpower = 0; new TrainingSystem().Tick(bsim);
        Check(bu.TrainingDays == 29 && bw.CA.Manpower == 0, "no manpower: the day is skipped too");
        bu.Supplied = false; bw.CA.Manpower = 1000000; new TrainingSystem().Tick(bsim);
        Check(bu.TrainingDays == 29, "out of supply: the day is skipped too");
        // enemy attack interrupts training
        var iw = Load(db, baseJson); var isim = iw.Sim; iw.CB.Money = 10000 * Fx.One; iw.CB.Manpower = 1000000;
        var iu = iw.U(iw.DefId); isim.Tick();
        isim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = iw.B, UnitIds = new List<int> { iu.Id }, Days = 40 });
        isim.ExecuteNow(new MoveUnitsCommand { CountryIndex = iw.A, UnitIds = new List<int> { iw.AtkId1 }, TargetTile = iw.TileB });
        for (int i = 0; i < 3; i++) isim.Tick();
        Check(iu.TrainingDays == 0 && iw.St.Battles.Count > 0, "a battle on the tile ends the training");

        // ---------------------------------------------------------------- reinforcement
        Console.WriteLine("[reinforcement: priority toggle]");
        var rw0 = Reinf(db, baseJson, false);
        var rw1 = Reinf(db, baseJson, true);
        Console.WriteLine("  strength after 10 days from 40: natural " + Fx.Format(rw0.Strength, 1) + " | priority " + Fx.Format(rw1.Strength, 1) + "; manpower " + rw0.PeopleSpent + " vs " + rw1.PeopleSpent);
        Check(rw0.Strength > 40 * Fx.One && rw1.Strength > rw0.Strength, "natural recovery is free and slow, the priority restores strength faster");
        Check(rw1.PeopleSpent < rw0.PeopleSpent, "the priority is paid from the manpower pool (same income, " + (rw0.PeopleSpent - rw1.PeopleSpent) + " people less in the pool)");
        // the daily bill, measured on the system alone
        var dw = Load(db, baseJson); dw.St.Wars.Clear(); var du = dw.U(dw.AtkId2); var dst = Divisions.StatsOf(dw.Sim, du);
        long perDay = Fx.FromDouble(rules.ReinforceStrengthPerDay);
        du.Strength = 40 * Fx.One; du.Supplied = true; du.Reinforce = true; dw.CA.Manpower = 1000000;
        new ReinforcementSystem().Tick(dw.Sim);
        Check(du.Strength == 40 * Fx.One + perDay && 1000000 - dw.CA.Manpower == dst.Manpower * perDay / dst.MaxStrength, "one day: +" + Fx.Format(perDay, 1) + " strength for " + (1000000 - dw.CA.Manpower) + " of the division's " + dst.Manpower + " men");
        du.Strength = 40 * Fx.One; dw.CA.Manpower = 0; new ReinforcementSystem().Tick(dw.Sim);
        Check(du.Strength == 40 * Fx.One, "an empty manpower pool: nothing is restored");
        dw.CA.Manpower = 10; new ReinforcementSystem().Tick(dw.Sim);
        Check(dw.CA.Manpower == 0 && du.Strength > 40 * Fx.One && du.Strength < 40 * Fx.One + perDay, "a small pool is spent in full for a smaller gain (+" + Fx.Format(du.Strength - 40 * Fx.One, 2) + ")");
        du.Strength = dst.MaxStrength; dw.CA.Manpower = 1000; new ReinforcementSystem().Tick(dw.Sim);
        Check(dw.CA.Manpower == 1000, "a full-strength division costs nothing");
        du.Strength = 40 * Fx.One; du.Supplied = false; dw.CA.Manpower = 1000; new ReinforcementSystem().Tick(dw.Sim);
        Check(du.Strength == 40 * Fx.One && dw.CA.Manpower == 1000, "out of supply: no reinforcement");
        var rw = Load(db, baseJson);
        err = rw.Sim.ExecuteNow(new ReinforceCommand { CountryIndex = rw.A, UnitIds = new List<int>(), On = true }); Check(err == "no_units", "nothing selected: " + err);
        err = rw.Sim.ExecuteNow(new ReinforceCommand { CountryIndex = rw.A, UnitIds = new List<int> { rw.DefId }, On = true }); Check(err == "unknown_unit", "not my division: " + err);
        err = rw.Sim.ExecuteNow(new ReinforceCommand { CountryIndex = rw.A, UnitIds = new List<int> { rw.AtkId1, rw.AtkId2 }, On = true });
        Check(err == null && rw.U(rw.AtkId1).Reinforce && rw.U(rw.AtkId2).Reinforce, "priority switched on for two divisions");
        err = rw.Sim.ExecuteNow(new ReinforceCommand { CountryIndex = rw.A, UnitIds = new List<int> { rw.AtkId1 }, On = false });
        Check(err == null && !rw.U(rw.AtkId1).Reinforce && rw.U(rw.AtkId2).Reinforce, "and off again for one");

        // ---------------------------------------------------------------- AI
        Console.WriteLine("[AI: army, commander, reinforcement priority]");
        var aw = ScenarioBuilder.Build(db, sc, map); var asim = ScenarioBuilder.StartGame(db, aw, sc);
        int errsBefore = 0;
        for (int i = 0; i < 40; i++) { asim.Tick(); errsBefore += asim.CommandErrors.Count; }
        int armies = 0, led = 0, bestOk = 0, allIn = 0, countries = 0;
        foreach (var c in aw.Countries)
        {
            if (!c.IsAI || !c.Alive || !aw.Units.Any(u => u.Owner == c.Index)) continue;
            countries++;
            if (c.Groups.Count == 1) armies++;
            var lead = c.Groups.Count > 0 ? Commanders.OfArmy(c, c.Groups[0].Id) : null;
            if (lead != null) { led++; if (c.Commanders.All(m => m.AssignedArmy != 0 || m.Level < lead.Level || (m.Level == lead.Level && m.Xp <= lead.Xp))) bestOk++; }
            if (c.Groups.Count > 0 && aw.Units.Where(u => u.Owner == c.Index).All(u => u.Group == c.Groups[0].Id)) allIn++;
        }
        Check(countries > 0 && armies == countries && led == countries, "every AI country with divisions runs one army with a commander (" + led + "/" + countries + ")");
        Check(bestOk == led, "the AI picked the best free commander (highest level, then XP)");
        int unitsAI = aw.Units.Count(u => aw.Countries[u.Owner].IsAI), inArmy = aw.Units.Count(u => aw.Countries[u.Owner].IsAI && u.Group != 0);
        Check(inArmy * 100 >= unitsAI * 85, "AI divisions join the army (" + inArmy + " of " + unitsAI + "; the ones recruited since the last think are still loose)");
        var hurt = aw.Units.First(u => aw.Countries[u.Owner].IsAI); hurt.Strength = 10 * Fx.One; hurt.Reinforce = false;
        aw.Countries[hurt.Owner].Manpower = 5000000;
        for (int i = 0; i < 8; i++) asim.Tick();
        Check(hurt.Reinforce || !aw.Units.Contains(hurt), "AI turns on the reinforcement priority for a damaged division when manpower exists");

        // ---------------------------------------------------------------- save / load
        Console.WriteLine("[save / load with commanders]");
        var sw = Load(db, baseJson); var ssim = sw.Sim;
        sw.CA.Money = 10000 * Fx.One; sw.CA.Manpower = 1000000;
        ssim.ExecuteNow(new CreateGroupCommand { CountryIndex = sw.A, Name = "Save army" });
        int sg = sw.CA.Groups[0].Id;
        ssim.ExecuteNow(new AssignGroupCommand { CountryIndex = sw.A, GroupId = sg, UnitIds = new List<int> { sw.AtkId1, sw.AtkId2 } });
        sw.CA.Commanders[0].Traits = new List<string> { "trait_aggressive", "trait_logistician" }; sw.CA.Commanders[0].Level = 3;
        ssim.ExecuteNow(new AssignCommanderCommand { CountryIndex = sw.A, Commander = sw.CA.Commanders[0].Id, Army = sg });
        var trainee = ssim.SpawnUnit(sw.A, sw.CA.Templates[0].Id, CityTile(sw)); ssim.Tick();
        ssim.ExecuteNow(new TrainDivisionsCommand { CountryIndex = sw.A, UnitIds = new List<int> { trainee.Id }, Days = 60 });
        sw.U(sw.AtkId2).Strength = 55 * Fx.One; ssim.ExecuteNow(new ReinforceCommand { CountryIndex = sw.A, UnitIds = new List<int> { sw.AtkId2 }, On = true });
        ssim.ExecuteNow(new MoveUnitsCommand { CountryIndex = sw.A, UnitIds = new List<int> { sw.AtkId1 }, TargetTile = sw.TileB });
        for (int i = 0; i < 12; i++) ssim.Tick();
        var loaded = SaveSystem.FromJson(SaveSystem.ToJson(sw.St)); var lsim = new Simulation(db, loaded);
        Check(Describe(sw.St) == Describe(loaded) && loaded.Countries[sw.A].Commanders[0].AssignedArmy == sg, "commanders (level, XP, traits, army) survive the round trip");
        var lt = lsim.Cache.UnitById[trainee.Id];
        Check(lt.TrainingDays == trainee.TrainingDays && lt.TrainingDays > 0 && lsim.Cache.UnitById[sw.AtkId2].Reinforce, "training days and the reinforcement priority survive too");
        for (int i = 0; i < 80; i++) { ssim.Tick(); lsim.Tick(); }
        Check(SaveSystem.Checksum(sw.St) == SaveSystem.Checksum(loaded), "continuing after the load gives an identical game (battle XP, training, reinforcement)");
        Check(Describe(sw.St) == Describe(loaded) && loaded.Countries[sw.A].Commanders[0].Xp > 0, "commander XP identical after 80 more days (" + Fx.Format(loaded.Countries[sw.A].Commanders[0].Xp, 1) + ")");
        // old saves are rejected with a clear error
        string json = SaveSystem.ToJson(sw.St);
        string old = json.Replace("\"Version\":" + GameState.CurrentVersion, "\"Version\":1");
        Check(old != json, "save version is part of the file (version " + GameState.CurrentVersion + ")");
        try { SaveSystem.FromJson(old); Check(false, "an old save must be rejected"); }
        catch (SaveVersionException e) { Check(e.SaveVersion == 1 && e.Message.Contains("version 1") && e.Message.Contains("version " + GameState.CurrentVersion), "old save rejected with a clear message: \"" + e.Message + "\""); }
        Console.WriteLine(fails == 0 ? "  commander tests OK" : "  commander tests: " + fails + " FAILED");
        return fails;
    }

    // ---------------------------------------------------------------- helpers

    sealed class Lead { public int Level = 1; public string[] Traits = new string[0]; }

    sealed class Outcome
    {
        public long DefStrength, AtkStrength, CmdXp; public int CmdLevel, Days; public bool Battle;
        public long Organization, Trench, Strength; public bool Supplied; public long PeopleSpent;
    }

    static string Describe(GameState s)
    {
        return string.Join(";", s.Countries.Select(c => c.Tag + ":" + string.Join(",", c.Commanders.Select(m => m.Id + "/" + m.Name + "/" + m.Level + "/" + m.Xp + "/" + string.Join("+", m.Traits) + "/" + m.AssignedArmy))));
    }

    static int CityTile(World w) { return w.St.Regions[w.CA.CapitalRegion].CityTile; }

    /// <summary>Two neighbouring countries with two adjacent free land tiles; A has two divisions on TileA, B one on TileB; they are at war; both human (no AI orders).</summary>
    static World BuildDuel(Database db, ScenarioDef sc, MapData map)
    {
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        sim.Tick();   // fills the supply picture: both tiles must be inside their owner's supply
        for (int t = 0; t < st.Tiles.Length; t++)
        {
            var T0 = st.Tiles[t]; int a = T0.Controller;
            if (a < 0 || !sim.Cache.IsSupplied(a, t) || db.Terrains[T0.Terrain].IsWater || !db.Terrains[T0.Terrain].Passable || sim.Cache.UnitsAt(t).Count > 0 || st.Countries[a].Minor || st.Countries[a].CannotDeclareWar) continue;
            for (int d = 0; d < TileGraph.MaxDegree; d++)
            {
                int nb = sim.Graph.Neighbor(t, d); if (nb < 0) continue;
                var T1 = st.Tiles[nb]; int b = T1.Controller;
                if (b < 0 || b == a || !sim.Cache.IsSupplied(b, nb) || db.Terrains[T1.Terrain].IsWater || !db.Terrains[T1.Terrain].Passable || sim.Cache.UnitsAt(nb).Count > 0 || st.Countries[b].Minor) continue;
                if (sim.Allied(a, b) || sim.AtWar(a, b)) continue;
                var w = new World { St = st, Sim = sim, A = a, B = b, TileA = t, TileB = nb };
                st.Countries[a].IsAI = false; st.Countries[b].IsAI = false; st.Countries[a].AutoCover = false; st.Countries[b].AutoCover = false;   // no automatic retreat in the duels (Retreat.cs)
                st.Wars.Add(new WarState { Id = st.NextWarId++, Attackers = new List<int> { a }, Defenders = new List<int> { b }, Started = st.Date });
                w.AtkId1 = sim.SpawnUnit(a, st.Countries[a].Templates[0].Id, t).Id;
                w.AtkId2 = sim.SpawnUnit(a, st.Countries[a].Templates[0].Id, t).Id;
                w.DefId = sim.SpawnUnit(b, st.Countries[b].Templates[0].Id, nb).Id;
                st.Countries[a].Money = 100000 * Fx.One; st.Countries[b].Money = 100000 * Fx.One;
                st.Countries[a].Manpower = 5000000; st.Countries[b].Manpower = 5000000;
                return w;
            }
        }
        return null;
    }

    /// <summary>Gives country `side` (A or B) a commander of the given level and traits over the given divisions (group + assign commands).</summary>
    static void Lead_(World w, int country, Lead lead, params int[] unitIds)
    {
        var c = w.St.Countries[country];
        w.Sim.ExecuteNow(new CreateGroupCommand { CountryIndex = country, Name = "Army" });
        int g = c.Groups[c.Groups.Count - 1].Id;
        w.Sim.ExecuteNow(new AssignGroupCommand { CountryIndex = country, GroupId = g, UnitIds = new List<int>(unitIds) });
        var m = c.Commanders[0]; m.Level = lead.Level; m.Xp = 0; m.Traits = new List<string>(lead.Traits);
        string err = w.Sim.ExecuteNow(new AssignCommanderCommand { CountryIndex = country, Commander = m.Id, Army = g });
        if (err != null) throw new Exception("test setup: assign failed: " + err);
    }

    /// <summary>A attacks B for `days` days; `atkLead` leads both divisions of A, `defLead` the division of B.</summary>
    static Outcome Duel(Database db, string json, int days, Lead atkLead, Lead defLead)
    {
        var w = Load(db, json);
        if (atkLead != null) Lead_(w, w.A, atkLead, w.AtkId1, w.AtkId2);
        if (defLead != null) Lead_(w, w.B, defLead, w.DefId);
        string err = w.Sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = w.A, UnitIds = new List<int> { w.AtkId1, w.AtkId2 }, TargetTile = w.TileB });
        if (err != null) throw new Exception("test setup: attack order failed: " + err);
        long xp0 = w.CA.Commanders.Count > 0 ? w.CA.Commanders[0].Xp : 0;   // a generated commander may start with XP (levels 2-5): count only what the duel earned
        int fought = 0;
        for (int i = 0; i < days; i++) { w.Sim.Tick(); if (w.St.Battles.Count > 0) fought++; }   // a battle that exists at the end of a tick resolved that day
        var o = new Outcome { Battle = w.St.Battles.Count > 0, Days = fought };
        UnitState d, a1, a2;
        o.DefStrength = w.Sim.Cache.UnitById.TryGetValue(w.DefId, out d) ? d.Strength : 0;
        o.AtkStrength = (w.Sim.Cache.UnitById.TryGetValue(w.AtkId1, out a1) ? a1.Strength : 0) + (w.Sim.Cache.UnitById.TryGetValue(w.AtkId2, out a2) ? a2.Strength : 0);
        if (w.CA.Commanders.Count > 0) { o.CmdXp = w.CA.Commanders[0].Xp - xp0; o.CmdLevel = w.CA.Commanders[0].Level; }
        return o;
    }

    /// <summary>Peace and quiet: no war, A's divisions idle for `days` days; `lead` leads them. Reports division AtkId2.</summary>
    static Outcome Idle(Database db, string json, int days, Lead lead, Action<World> tweak)
    {
        var w = Load(db, json);
        w.St.Wars.Clear();
        if (lead != null) Lead_(w, w.A, lead, w.AtkId1, w.AtkId2);
        if (tweak != null) tweak(w);
        for (int i = 0; i < days; i++) w.Sim.Tick();
        var u = w.U(w.AtkId2);
        return new Outcome { Organization = u.Organization, Trench = u.Trench, Strength = u.Strength, Supplied = u.Supplied };
    }

    /// <summary>Moves A's second division to a tile held by a country far away: no supply there.</summary>
    static void PlaceFar(World w)
    {
        var u = w.U(w.AtkId2);
        int best = -1, bestD = -1;
        for (int t = 0; t < w.St.Tiles.Length; t++)
        {
            var T = w.St.Tiles[t];
            if (T.Controller < 0 || T.Controller == w.A || T.Controller == w.B || w.Sim.Allied(w.A, T.Controller) || w.Sim.AtWar(w.A, T.Controller)) continue;
            if (w.Sim.Cache.UnitsAt(t).Count > 0) continue;
            var terr = w.Sim.Db.Terrains[T.Terrain]; if (terr.IsWater || !terr.Passable) continue;
            int dist = w.Sim.Graph.Distance(t, w.TileA);
            if (dist > bestD) { bestD = dist; best = t; }
        }
        w.Sim.Cache.MoveUnit(u, best);
    }

    /// <summary>A damaged division of A (strength 40) idles for 10 days with the priority on/off and the given manpower pool.</summary>
    static Outcome Reinf(Database db, string json, bool on)
    {
        var w = Load(db, json);
        w.St.Wars.Clear();
        var u = w.U(w.AtkId2); u.Strength = 40 * Fx.One;
        w.CA.Manpower = 1000000;
        if (on) w.Sim.ExecuteNow(new ReinforceCommand { CountryIndex = w.A, UnitIds = new List<int> { u.Id }, On = true });
        for (int i = 0; i < 10; i++) w.Sim.Tick();
        return new Outcome { Strength = u.Strength, PeopleSpent = w.CA.Manpower };   // PeopleSpent = what is left in the pool (same income in both runs)
    }
}
