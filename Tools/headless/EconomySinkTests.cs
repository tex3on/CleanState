using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// Economy sinks and caps (Economy.cs, EconomySystem, PopulationSystem, DisbandUnitsCommand, the AI budget rules). Called from FoundationTest.
// mcs-compatible: no FirstOrDefault(predicate, default), no lambda parameter that shadows an outer local.
public static class EconomySinkTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    /// <summary>An all-human game with no divisions and no alliances, one tick played (so every flow is filled in).</summary>
    static Simulation Build(Database db, ScenarioDef sc, MapData map, out GameState st)
    {
        st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        foreach (var c in st.Countries) c.IsAI = false;
        foreach (var u in st.Units.ToArray()) sim.DestroyUnit(u);
        st.Alliances.Clear();
        sim.Tick();
        return sim;
    }

    static int Spawn(Simulation sim, int country, int count)
    {
        var st = sim.State; var c = st.Countries[country];
        Divisions.EnsureDefaults(sim, c);
        int tpl = c.Templates[0].Id, tile = st.Regions[c.CapitalRegion].CityTile;
        for (int i = 0; i < count; i++) sim.SpawnUnit(country, tpl, tile);
        return tpl;
    }

    static int FirstAliveWithRegions(GameState st, int minRegions, int skip)
    {
        for (int i = 0; i < st.Countries.Count; i++)
        {
            if (i == skip || !st.Countries[i].Alive) continue;
            int n = 0; foreach (var r in st.Regions) if (r.Owner == i && r.Controller == i) n++;
            if (n >= minRegions) return i;
        }
        return -1;
    }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[economy sinks and caps]");
        var rl = db.Rules;
        Check(rl.TargetGameYears >= 1, "rules: targetGameYears = " + rl.TargetGameYears);
        Check(rl.ManpowerPoolCapShare > 0 && rl.BuildingUpkeepPerYear > 0 && rl.SupplyPointUpkeepPerDay > 0 && rl.TreasuryOverflowDecay > 0 && rl.TreasuryFreeMonths > 0 && rl.ManpowerUpkeepPerYear > 0 && rl.UpkeepPerExtraDivision > 0,
            "rules: every sink is switched on (pool cap " + rl.ManpowerPoolCapShare + ", building upkeep " + rl.BuildingUpkeepPerYear + "/yr, supply point " + rl.SupplyPointUpkeepPerDay + "/day, leak " + rl.TreasuryOverflowDecay + " above " + rl.TreasuryFreeMonths + " months)");

        GameState st; var sim = Build(db, sc, map, out st);
        int n = st.Countries.Count;

        // ---------------------------------------------------------------- food: the tooltip's numbers are what the population system does (session 19)
        bool foodSum = true, foodPop = true; string foodBad = "";
        var popBefore = new long[n]; var rep = new Economy.FoodReport[n];
        for (int i = 0; i < n; i++)
        {
            var c = st.Countries[i]; if (!c.Alive) continue;
            rep[i] = Economy.Food(sim, i);
            long fd = rep[i].Surplus - rep[i].Deficit - c.FoodBalance; if (fd < 0) fd = -fd;
            if (fd > 100 + Math.Abs(c.FoodBalance) / 1000) { foodSum = false; foodBad += " " + c.Tag + " sum off by " + fd; }   // the balance was taken before today's population change, so a few thousandths of a point differ
            foreach (var r in st.Regions) if (r.Owner == i && r.Controller == i) popBefore[i] += r.Population;
        }
        sim.Tick();
        for (int i = 0; i < n; i++)
        {
            var c = st.Countries[i]; if (!c.Alive) continue;
            long after = 0; foreach (var r in st.Regions) if (r.Owner == i && r.Controller == i) after += r.Population;
            long real = after - popBefore[i], diff = real - rep[i].PopChange; if (diff < 0) diff = -diff;
            if (diff > 50 + Math.Abs(real) / 100) { foodPop = false; foodBad += " " + c.Tag + " pop " + rep[i].PopChange + " vs " + real; }
        }
        Check(foodSum, "Economy.Food: surplus - deficit = the country's food balance (within rounding), for every country");
        Check(foodPop, "Economy.Food: PopChange is what PopulationSystem applies on the next day" + foodBad);
        Check(rep[st.PlayerCountry >= 0 ? st.PlayerCountry : 0].Regions > 0, "Economy.Food counts the regions of the country");

        // ---------------------------------------------------------------- money bookkeeping
        bool rate = true, sumOk = true;
        for (int i = 0; i < n; i++)
        {
            var c = st.Countries[i]; if (!c.Alive) continue;
            var f = sim.Flow[i];
            if (c.MoneyRate != f.Revenue - f.UnitUpkeep - f.BuildingUpkeep - f.SupplyUpkeep) rate = false;
            if (f.MoneyUpkeep != Economy.MoneyUpkeep(sim, i)) sumOk = false;
        }
        Check(rate, "net income = revenue - division upkeep - building upkeep - supply point upkeep, for every country");
        Check(sumOk, "the flow's total upkeep equals Economy.MoneyUpkeep (the same number the AI and the report use)");
        long bsum = 0; for (int i = 0; i < n; i++) bsum += sim.Flow[i].BuildingUpkeep;
        Check(bsum > 0, "finished buildings cost upkeep (" + Fx.Format(bsum, 1) + " a day over all countries)");

        // ---------------------------------------------------------------- division upkeep: count and experience
        int x = FirstAliveWithRegions(st, 2, -1);
        var cx = st.Countries[x];
        int tpl = Spawn(sim, x, 1);
        long one = Economy.UnitUpkeep(sim, x), baseUp = Divisions.StatsOf(sim, st.Units.Last(u => u.Owner == x)).Upkeep;
        Check(one == baseUp && baseUp > 0, "one fresh division costs its template upkeep: " + Fx.Format(one, 2));
        Spawn(sim, x, rl.UpkeepFreeDivisions - 1);
        long free = Economy.UnitUpkeep(sim, x);
        Check(free == baseUp * rl.UpkeepFreeDivisions, rl.UpkeepFreeDivisions + " divisions (the free number) cost exactly " + rl.UpkeepFreeDivisions + " x the template: " + Fx.Format(free, 2));
        int extra = 10; Spawn(sim, x, extra);
        long big = Economy.UnitUpkeep(sim, x), expect = Fx.Mul(baseUp * (rl.UpkeepFreeDivisions + extra), Fx.One + Fx.FromDouble(rl.UpkeepPerExtraDivision) * extra);
        Check(big == expect && big > baseUp * (rl.UpkeepFreeDivisions + extra), "every division is dearer in a bigger army: " + (rl.UpkeepFreeDivisions + extra) + " divisions cost " + Fx.Format(big, 2) + " (expected " + Fx.Format(expect, 2) + ")");
        long manBefore = Economy.UnitManpowerUpkeep(sim, x);
        foreach (var u in st.Units) if (u.Owner == x) u.Experience = Fx.FromDouble(rl.ExperienceMax);
        long veteran = Economy.UnitUpkeep(sim, x), expectVet = Fx.Mul(big, Fx.One + Fx.FromDouble(rl.UpkeepExperienceFactor));
        Check(Math.Abs(veteran - expectVet) <= 20 && veteran > big, "veterans cost more: full experience x" + (1 + rl.UpkeepExperienceFactor) + " -> " + Fx.Format(veteran, 2));
        long manVet = Economy.UnitManpowerUpkeep(sim, x);
        Check(manVet > manBefore && manBefore > 0, "people upkeep grows with experience too: " + manBefore + " -> " + manVet + " a day");
        long perDivision = (long)Divisions.StatsOf(sim, st.Units.Last(w => w.Owner == x)).Manpower;
        var keep = st.Units.First(w => w.Owner == x);
        foreach (var u in st.Units.ToArray()) if (u.Owner == x && u != keep) sim.DestroyUnit(u);
        keep.Experience = 0;
        long oneDivMan = Economy.UnitManpowerUpkeep(sim, x);
        Check(oneDivMan == perDivision * Fx.FromDouble(rl.ManpowerUpkeepPerYear) / 365 / Fx.One, "one fresh division costs manpower x " + rl.ManpowerUpkeepPerYear + " / 365 people a day: " + oneDivMan);
        foreach (var u in st.Units.ToArray()) if (u.Owner == x) sim.DestroyUnit(u);

        // ---------------------------------------------------------------- supply point upkeep
        {
            var sp = new SupplyPointState { Id = st.NextSupplyPointId++, Tile = st.Regions[cx.CapitalRegion].CityTile, Owner = x, DaysLeft = 0 };
            long before = Economy.SupplyUpkeep(sim, x);
            st.SupplyPoints.Add(sp);
            long after = Economy.SupplyUpkeep(sim, x);
            Check(after - before == Fx.FromDouble(rl.SupplyPointUpkeepPerDay), "a working supply point costs " + rl.SupplyPointUpkeepPerDay + " a day (" + Fx.Format(after - before, 2) + ")");
            sp.DaysLeft = 5;
            Check(Economy.SupplyUpkeep(sim, x) == before, "a point still under construction costs nothing yet");
            st.SupplyPoints.Remove(sp);
        }

        // ---------------------------------------------------------------- manpower pool cap
        long cap = Economy.PoolCap(sim, x);
        Check(cap > 0 && cap == Economy.PopulationUnderControl(sim, x) * Fx.FromDouble(rl.ManpowerPoolCapShare) / Fx.One, "pool cap = " + (rl.ManpowerPoolCapShare * 100) + " % of the population under control: " + cap);
        cx.Manpower = 0;
        for (int d = 0; d < 800; d++) sim.Tick();
        Check(Math.Abs(cx.Manpower - Economy.PoolCap(sim, x)) <= Economy.PoolCap(sim, x) / 1000, "the pool fills up to the cap and stops there, give or take a day of population change (" + cx.Manpower + " of " + Economy.PoolCap(sim, x) + ")");
        Check(sim.Flow[x].ManpowerTrim > 0, "the intake above the cap is cut every day (" + sim.Flow[x].ManpowerTrim + " people today)");
        long cap0 = Economy.PoolCap(sim, x);
        cx.Manpower = cap0 * 5;   // a grant far above the cap
        sim.Tick();
        long afterOne = cx.Manpower;
        Check(afterOne < cap0 * 5 && afterOne > cap0 * 2, "a pool far above the cap does not vanish at once, it melts: " + cap0 * 5 + " -> " + afterOne);
        for (int d = 0; d < 150; d++) sim.Tick();
        Check(cx.Manpower <= cap0 + cap0 / 100, "... and is back at the cap within 150 days (" + cx.Manpower + " vs " + cap0 + ")");

        // ---------------------------------------------------------------- treasury overflow
        {
            var f = sim.Flow[x];
            cx.Money = 0; sim.Tick();
            Check(f.Overflow == 0, "a poor treasury loses nothing");
            long allowance = Economy.TreasuryAllowance(rl, f.Revenue);
            cx.Money = allowance * 3;
            sim.Tick();
            long excess = allowance * 3 + cx.MoneyRate - allowance;   // the excess after today's income
            long loss = Fx.Mul(excess, Fx.FromDouble(rl.TreasuryOverflowDecay));
            Check(f.Overflow == loss && loss > 0, "a treasury above " + rl.TreasuryFreeMonths + " months of revenue leaks " + (rl.TreasuryOverflowDecay * 100) + " % of the excess a day: " + Fx.Format(f.Overflow, 1) + " (expected " + Fx.Format(loss, 1) + ")");
            cx.Money = allowance; sim.Tick();
            Check(f.Overflow == 0 || cx.MoneyRate <= 0 || f.Overflow <= Fx.Mul(cx.MoneyRate, Fx.FromDouble(rl.TreasuryOverflowDecay)), "at the allowance only the day's income can leak");
        }

        // ---------------------------------------------------------------- a peace deal moves income, upkeep and people together
        {
            int a = FirstAliveWithRegions(st, 2, x), b = FirstAliveWithRegions(st, 3, a);
            if (b == x) b = FirstAliveWithRegions(st, 3, a == x ? -1 : a);
            int ri = -1;
            for (int k = 0; k < st.Regions.Count && ri < 0; k++) { var r = st.Regions[k]; if (r.Owner == b && r.Controller == b && k != st.Countries[b].CapitalRegion && r.Population > 0) ri = k; }
            Check(a >= 0 && b >= 0 && a != b && ri >= 0, "found a loser with a transferable region");
            var reg = st.Regions[ri];
            reg.Buildings["market"] = 3; reg.Buildings["civilian_industry"] = 4; reg.Buildings["military_industry"] = 2;   // a crowded region, dearer per building
            sim.Tick();
            long upA = Economy.MoneyUpkeep(sim, a), upB = Economy.MoneyUpkeep(sim, b), regUp = Economy.RegionBuildingUpkeep(sim, reg);
            long popR = reg.Population, capA = Economy.PoolCap(sim, a), capB = Economy.PoolCap(sim, b);
            long plain = 0; foreach (var kv in reg.Buildings) plain += Economy.BuildingUpkeep(rl, db.BuildingById[kv.Key], kv.Value);
            Check(regUp > plain, "a crowded region pays more than the plain sum of its buildings (" + Fx.Format(regUp, 2) + " vs " + Fx.Format(plain, 2) + ")");
            long totalBefore = 0; for (int i = 0; i < n; i++) totalBefore += Economy.MoneyUpkeep(sim, i);
            long revBeforeA = sim.Flow[a].Revenue;
            st.Countries[b].Manpower = capB;                        // loser's pool is full
            long poolA = st.Countries[a].Manpower;

            DiplomacySystem.TransferRegion(sim, ri, a);
            Check(Economy.MoneyUpkeep(sim, a) == upA + regUp && Economy.MoneyUpkeep(sim, b) == upB - regUp, "the region's upkeep moves with it: winner +" + Fx.Format(regUp, 2) + ", loser -" + Fx.Format(regUp, 2));
            long totalAfter = 0; for (int i = 0; i < n; i++) totalAfter += Economy.MoneyUpkeep(sim, i);
            Check(totalAfter == totalBefore, "the total upkeep of the world does not change (no building is paid twice or by nobody)");
            long share = Fx.FromDouble(rl.ManpowerPoolCapShare);
            Check(Math.Abs(Economy.PoolCap(sim, a) - (capA + popR * share / Fx.One)) <= 1 && Math.Abs(Economy.PoolCap(sim, b) - (capB - popR * share / Fx.One)) <= 1, "the pool cap follows the population: winner +" + popR * share / Fx.One + ", loser -" + popR * share / Fx.One);
            Check(st.Countries[a].Manpower == poolA, "no people teleport with the region: the winner's pool is unchanged on the day");
            sim.Tick();
            Check(sim.Flow[b].BuildingUpkeep < upB && sim.Flow[a].BuildingUpkeep > 0, "the next day's flows agree (loser pays less building upkeep)");
            Check(sim.Flow[a].Revenue >= revBeforeA - Fx.One, "the winner's revenue does not fall (the region's yields went with it, minus unrest)");
            long meltFrom = st.Countries[b].Manpower, capNowB = Economy.PoolCap(sim, b);
            Check(meltFrom < capB && meltFrom >= capNowB, "the loser's pool above its new cap melts, it is not erased: " + meltFrom + " (cap " + capNowB + ")");
            for (int d = 0; d < 200; d++) sim.Tick();
            Check(st.Countries[b].Manpower <= Economy.PoolCap(sim, b) + Economy.PoolCap(sim, b) / 100, "200 days later the loser is at its new cap (" + st.Countries[b].Manpower + " of " + Economy.PoolCap(sim, b) + ")");
            Check(st.Countries[a].Money > -1000000 && st.Countries[b].Money > -1000000 && st.Countries[a].Manpower >= 0 && st.Countries[b].Manpower >= 0, "no negative pools after the transfer");
        }

        // ---------------------------------------------------------------- disbanding
        {
            GameState s2; var sim2 = Build(db, sc, map, out s2);
            int p = FirstAliveWithRegions(s2, 2, -1), q = FirstAliveWithRegions(s2, 2, p);
            Spawn(sim2, p, 4);
            var mine = s2.Units.Where(u => u.Owner == p).Select(u => u.Id).ToList();
            Check(sim2.ExecuteNow(new DisbandUnitsCommand { CountryIndex = p, UnitIds = new List<int> { 999999 } }) == "no_units", "disband: unknown division -> no_units");
            Check(sim2.ExecuteNow(new DisbandUnitsCommand { CountryIndex = q, UnitIds = mine }) == "no_units", "disband: not your divisions -> no_units");
            var first = s2.Units.First(u => u.Owner == p); first.BattleId = 7;
            Check(sim2.ExecuteNow(new DisbandUnitsCommand { CountryIndex = p, UnitIds = new List<int> { first.Id } }) == "in_battle", "disband: in battle -> in_battle");
            first.BattleId = 0;
            long up4 = Economy.UnitUpkeep(sim2, p);
            string err = sim2.ExecuteNow(new DisbandUnitsCommand { CountryIndex = p, UnitIds = new List<int> { first.Id, mine[1] } });
            Check(err == null && s2.Units.Count(u => u.Owner == p) == 2 && Economy.UnitUpkeep(sim2, p) < up4, "disband in peace: two divisions gone, upkeep falls " + Fx.Format(up4, 2) + " -> " + Fx.Format(Economy.UnitUpkeep(sim2, p), 2));
            s2.Countries[p].PoliticalPower = 500 * Fx.One;
            s2.Countries[p].Money = 100000 * Fx.One;
            string war = sim2.ExecuteNow(new DeclareWarCommand { CountryIndex = p, Target = q });
            if (war == null) Check(sim2.ExecuteNow(new DisbandUnitsCommand { CountryIndex = p, UnitIds = new List<int> { mine[2] } }) == "at_war", "disband: not at war -> at_war");
            else Console.WriteLine("  (could not declare war to test at_war: " + war + ")");
        }

        // ---------------------------------------------------------------- AI: sheds an army it cannot pay for, never below its peace target
        {
            GameState s3; var sim3 = Build(db, sc, map, out s3);
            int poor = -1; long rev = long.MaxValue;
            for (int i = 0; i < s3.Countries.Count; i++) { var c = s3.Countries[i]; if (c.Alive && sim3.Flow[i].Revenue > 0 && sim3.Flow[i].Revenue < rev && c.CapitalRegion >= 0) { rev = sim3.Flow[i].Revenue; poor = i; } }
            var cp = s3.Countries[poor]; cp.IsAI = true; cp.Money = 0;
            int regions = 0; foreach (var r in s3.Regions) if (r.Owner == poor) regions++;
            int peaceTarget = 2 + regions / 2;
            Spawn(sim3, poor, peaceTarget + 40);
            int start = s3.Units.Count(u => u.Owner == poor);
            for (int d = 0; d < 400; d++) { sim3.Tick(); if (sim3.IsAtAnyWar(poor)) break; }
            int end = s3.Units.Count(u => u.Owner == poor);
            Check(!sim3.IsAtAnyWar(poor) && end < start && end >= peaceTarget, "the AI of the poorest country disbands surplus divisions in peace: " + start + " -> " + end + " (peace target " + peaceTarget + ")");
            Check(cp.MoneyRate >= 0 || end == peaceTarget, "... until its income is no longer negative (net " + Fx.Format(cp.MoneyRate, 1) + ")");
        }

        // ---------------------------------------------------------------- save / load with the sinks: the transient flows must not matter
        {
            var stA = ScenarioBuilder.Build(db, sc, map); var simA = ScenarioBuilder.StartGame(db, stA, sc);
            for (int i = 0; i < 303; i++) simA.Tick();
            var loaded = SaveSystem.FromJson(SaveSystem.ToJson(stA)); var simB = new Simulation(db, loaded);
            for (int i = 0; i < 400; i++) { simA.Tick(); simB.Tick(); }
            Check(SaveSystem.Checksum(stA) == SaveSystem.Checksum(loaded), "continuous game and a reloaded game agree after 400 more days with the sinks on");
            bool flowsEqual = true; for (int i = 0; i < stA.Countries.Count; i++) if (simA.Flow[i].Revenue != simB.Flow[i].Revenue || simA.Flow[i].MoneyUpkeep != simB.Flow[i].MoneyUpkeep) flowsEqual = false;
            Check(flowsEqual, "the transient flows are identical too");
        }

        Console.WriteLine(fails == 0 ? "  economy sinks OK" : "  economy sinks: " + fails + " FAILED");
        return fails;
    }
}
