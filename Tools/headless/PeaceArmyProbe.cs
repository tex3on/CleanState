using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GS.Core;

// Peace army probe: a human country (default LAB) does nothing hostile for N days, in four ways, and we log what happens to the organization of its divisions.
//   a) nothing touched   b) auto-cover on (what the Army panel button does: SetAutoCover + a standing front against every neighbour)
//   c) every division ordered to ONE own border tile   d) a standing front against the biggest neighbour, then auto-cover
// All other countries stay AI exactly as in a real game, so a war with the player can still happen; every day is tagged with "war" when it does.
// Run:  bash Tools/headless/run_tests.sh peace [tag=LAB] [days=120]      Output: Tools/headless/out/peace_army_report.md
// Why every org drop is attributed: after each tick a division whose organization fell is booked under the flags it had that day (unsupplied, over the soft
// stack limit, moving, in a battle, retreating); the same flags are what SupplySystem / CombatSystem / EnclaveSystem use to take organization away.
public static class PeaceArmyProbe
{
    sealed class DivLog { public int Id; public List<long> Org = new List<long>(); public long MaxOrg; public long MinOrg = long.MaxValue; public int MinDay; public long LossStack, LossSupply, LossBattle, LossOther; public int StackDays, UnsuppliedDays, WarDays; }

    public static int Main(string[] args)
    {
        string data = Environment.GetEnvironmentVariable("GS_DATA") ?? "Assets/StreamingAssets/Data";
        string tag = args.Length > 0 ? args[0] : "LAB";
        int days = args.Length > 1 ? int.Parse(args[1]) : 120;
        var db = DataLoader.LoadDatabase(data);
        MapData map; var sc = DataLoader.LoadScenario(data, "zemlya", out map);
        var sb = new StringBuilder();
        sb.AppendLine("# Peace army probe: " + tag + ", " + days + " days, scenario zemlya");
        sb.AppendLine();
        foreach (string mode in new[] { "a_nothing", "b_autocover", "c_move_to_border", "d_front_then_autocover" })
            Run(db, sc, map, tag, days, mode, sb);
        FoodSection(db, sc, map, tag, sb);
        string dir = "Tools/headless/out"; System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllText(dir + "/peace_army_report.md", sb.ToString());
        Console.Write(sb.ToString());
        return 0;
    }

    static void Run(Database db, ScenarioDef sc, MapData map, string tag, int days, string mode, StringBuilder o)
    {
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        var me = st.Countries.First(c => c.Tag == tag); int ci = me.Index;
        st.PlayerCountry = ci; me.IsAI = false; me.AutoCover = false;   // = GameRoot.StartAs
        var nbs = DiplomacySystem.Neighbors(sim, ci); nbs.Sort();

        o.AppendLine("## Scenario " + mode);
        o.AppendLine();
        // ---- day 0: where the start army stands
        var mine0 = st.Units.Where(u => u.Owner == ci).ToList();
        o.AppendLine("Start: " + mine0.Count + " divisions, neighbours " + string.Join(",", nbs.Select(n => st.Countries[n].Tag)) + ", capital tile " + st.Regions[me.CapitalRegion].CityTile);
        o.AppendLine();
        o.AppendLine("Tile stacks at day 0 (tile: divisions / StackSoft / frontage x1000):");
        foreach (var g in mine0.GroupBy(u => u.Tile).OrderBy(g => g.Key))
            o.AppendLine("- tile " + g.Key + ": " + g.Count() + " / " + sim.StackSoft(g.Key) + " / " + sim.Graph.Frontage(g.Key) + (g.Count() > sim.StackSoft(g.Key) ? "  **OVER**" : ""));
        o.AppendLine();

        // ---- the player's action at day 0
        string action = "none";
        if (mode == "b_autocover") { sim.ExecuteNow(new SetAutoCoverCommand { CountryIndex = ci, On = true }); foreach (int n in nbs) sim.ExecuteNow(new CreateStandingFrontCommand { CountryIndex = ci, Neighbour = n }); action = "SetAutoCover + standing front vs every neighbour"; }
        if (mode == "c_move_to_border")
        {
            int target = FirstBorderTile(sim, ci, nbs);
            var ids = mine0.Select(u => u.Id).ToList();
            string err = target < 0 ? "no_border_tile" : sim.ExecuteNow(new MoveUnitsCommand { CountryIndex = ci, UnitIds = ids, TargetTile = target });
            action = "MoveUnits of all " + ids.Count + " divisions to own border tile " + target + " (StackSoft " + (target >= 0 ? sim.StackSoft(target) : 0) + "), result " + (err ?? "ok");
        }
        if (mode == "d_front_then_autocover")
        {
            int n0 = nbs.OrderByDescending(n => BorderSize(sim, ci, n)).First();
            string e1 = sim.ExecuteNow(new CreateStandingFrontCommand { CountryIndex = ci, Neighbour = n0 });
            var f = FrontSystem.FindFront(sim, ci, n0);
            if (f != null) sim.ExecuteNow(new AutoDirectionsCommand { CountryIndex = ci, Front = f.Id });
            sim.ExecuteNow(new SetAutoCoverCommand { CountryIndex = ci, On = true });
            foreach (int n in nbs) if (FrontSystem.FindFront(sim, ci, n) == null) sim.ExecuteNow(new CreateStandingFrontCommand { CountryIndex = ci, Neighbour = n });
            action = "standing front vs " + st.Countries[n0].Tag + " (" + (e1 ?? "ok") + ") with directions, then SetAutoCover + fronts vs the others";
        }
        o.AppendLine("Action at day 0: " + action);
        o.AppendLine();
        if (mode == "a_nothing")
        {
            sim.Tick();   // the supply map is first computed on tick 1; scenario a is untouched, so this tick changes nothing for the others (they are separate games)
            o.AppendLine("Supply at day 1: capital range " + (db.Rules.SupplyRangeHexes + (int)(me.Mod(Modifiers.SupplyRange) / Fx.One)) + " steps; own tiles " + st.Tiles.Count(t => t.Controller == ci) + ", supplied " + Enumerable.Range(0, st.Tiles.Length).Count(t => st.Tiles[t].Controller == ci && sim.Cache.IsSupplied(ci, t)));
            foreach (int n in nbs)
            {
                var border = new List<int>();
                for (int t = 0; t < st.Tiles.Length; t++)
                {
                    if (st.Tiles[t].Controller != ci) continue;
                    for (int k = 0; k < TileGraph.MaxDegree; k++) { int x = sim.Graph.Neighbor(t, k); if (x >= 0 && st.Tiles[x].Controller == n) { border.Add(t); break; } }
                }
                int sup = border.Count(t => sim.Cache.IsSupplied(ci, t));
                o.AppendLine("- border with " + st.Countries[n].Tag + ": " + border.Count + " tiles, " + sup + " supplied, nearest to the capital: " + (border.Count == 0 ? -1 : border.Min(t => sim.Graph.Distance(st.Regions[me.CapitalRegion].CityTile, t))) + " steps");
            }
            o.AppendLine();
            sim = ScenarioBuilder.StartGame(db, st = ScenarioBuilder.Build(db, sc, map), sc); me = st.Countries.First(c => c.Tag == tag); st.PlayerCountry = ci; me.IsAI = false; me.AutoCover = false; mine0 = st.Units.Where(u => u.Owner == ci).ToList();   // fresh game for the run itself
        }

        // ---- the run
        var logs = new Dictionary<int, DivLog>(); var retreats = new List<string>(); int warDays = 0; var warTags = new HashSet<string>();
        var prevOrg = new Dictionary<int, long>();
        foreach (var u in mine0) prevOrg[u.Id] = u.Organization;
        var timeline = new List<string>(); int overDivDays = 0, unsuppDivDays = 0, divDays = 0;
        for (int d = 1; d <= days; d++)
        {
            sim.Tick();
            bool war = sim.IsAtAnyWar(ci); if (war) { warDays++; foreach (var w in st.Wars) if (w.Attackers.Contains(ci) || w.Defenders.Contains(ci)) foreach (int x in w.Attackers.Concat(w.Defenders)) if (x != ci) warTags.Add(st.Countries[x].Tag); }
            foreach (var e in sim.Events)
                if (e.Type == SimEventType.Message && e.Country == ci && e.Text != null && e.Text.StartsWith("retreat:"))
                {
                    var u = st.Units.FirstOrDefault(x => x.Id == e.Other);
                    retreats.Add("day " + d + " div " + e.Other + " " + e.Text + (u != null ? " tile " + u.Tile + " org " + Pct(sim, u) + "% supplied " + u.Supplied + " home " + Retreat.IsHome(sim, u) : "") + " war=" + war);
                }
            var mine = st.Units.Where(u => u.Owner == ci).OrderBy(u => u.Id).ToList();
            foreach (var u in mine)
            {
                DivLog L; if (!logs.TryGetValue(u.Id, out L)) { L = new DivLog { Id = u.Id }; logs[u.Id] = L; }
                var stats = Divisions.StatsOf(sim, u); L.MaxOrg = stats.MaxOrganization;
                long was; if (!prevOrg.TryGetValue(u.Id, out was)) was = u.Organization;
                long loss = was - u.Organization;
                int over = sim.Cache.UnitsAt(u.Tile).Count - sim.StackSoft(u.Tile);
                bool unsup = !u.Supplied, fighting = u.BattleId != 0 || CombatSystem.IsDefending(sim, u);
                divDays++; if (over > 0) { overDivDays++; L.StackDays++; } if (unsup) { unsuppDivDays++; L.UnsuppliedDays++; } if (war) L.WarDays++;
                if (loss > 0)
                {
                    if (fighting) L.LossBattle += loss;
                    else if (over > 0 && !unsup) L.LossStack += loss;
                    else if (unsup && over <= 0) L.LossSupply += loss;
                    else if (over > 0 && unsup) { long s2 = Fx.FromDouble(db.Rules.StackOrgLossPerDay) * over; if (s2 > loss) s2 = loss; L.LossStack += s2; L.LossSupply += loss - s2; }
                    else L.LossOther += loss;
                }
                if (u.Organization < L.MinOrg) { L.MinOrg = u.Organization; L.MinDay = d; }
                prevOrg[u.Id] = u.Organization;
                while (L.Org.Count < d) L.Org.Add(-1);
                L.Org.Add(u.Organization);
            }
            if (d % 10 == 0 || d == 1 || d == days)
            {
                var orgs = mine.Select(u => Pct(sim, u)).ToList();
                int overT = mine.Select(u => u.Tile).Distinct().Count(t => sim.Cache.UnitsAt(t).Count > sim.StackSoft(t));
                timeline.Add(string.Format("| {0} ({1}) | {2} | {3}% | {4}% | {5}% | {6}% | {7} | {8} | {9} | {10} |", d, st.Date, mine.Count, orgs.Count == 0 ? 0 : orgs.Min(), orgs.Count == 0 ? 0 : (int)orgs.Average(), mine.Count == 0 ? 0 : (int)mine.Average(u => (long)Fx.Div(u.Strength, Divisions.StatsOf(sim, u).MaxStrength) / 10), mine.Count(u => !u.Supplied) , overT, mine.Count(u => u.Path.Count > 0), mine.Count(u => u.Retreating), war ? "WAR" : "peace"));
            }
        }

        o.AppendLine("Timeline (own divisions):");
        o.AppendLine();
        o.AppendLine("| day (date) | divisions | min org | mean org | mean strength | unsupplied | tiles over StackSoft | with a path | retreating | state |");
        o.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        foreach (var t in timeline) o.AppendLine(t);
        o.AppendLine();
        o.AppendLine("Organization of every division over time (% of max; days 1,10,20,...):");
        o.AppendLine();
        o.AppendLine("| div | " + string.Join(" | ", Enumerable.Range(0, days / 10 + 1).Select(k => "d" + (k == 0 ? 1 : k * 10))) + " | min (day) | org lost to stack / supply / battle / other | days over soft / unsupplied |");
        o.AppendLine("|---|" + string.Join("|", Enumerable.Range(0, days / 10 + 1).Select(k => "---")) + "|---|---|---|");
        foreach (var L in logs.Values.OrderBy(l => l.Id))
        {
            var cells = new List<string>();
            for (int k = 0; k <= days / 10; k++) { int day = k == 0 ? 1 : k * 10; cells.Add(day < L.Org.Count && L.Org[day] >= 0 && L.MaxOrg > 0 ? (L.Org[day] * 100 / L.MaxOrg) + "" : "-"); }
            o.AppendLine("| " + L.Id + " | " + string.Join(" | ", cells) + " | " + (L.MinOrg == long.MaxValue ? "-" : (L.MinOrg * 100 / Math.Max(1, L.MaxOrg)) + "% (" + L.MinDay + ")") + " | " + Fx.Format(L.LossStack, 0) + " / " + Fx.Format(L.LossSupply, 0) + " / " + Fx.Format(L.LossBattle, 0) + " / " + Fx.Format(L.LossOther, 0) + " | " + L.StackDays + " / " + L.UnsuppliedDays + " |");
        }
        o.AppendLine();
        o.AppendLine("Totals: division-days " + divDays + ", over the soft stack limit " + overDivDays + " (" + (divDays == 0 ? 0 : overDivDays * 100 / divDays) + "%), unsupplied " + unsuppDivDays + ", days at war " + warDays + (warTags.Count > 0 ? " (with " + string.Join(",", warTags) + ")" : "") + ".");
        o.AppendLine();
        o.AppendLine("Retreat starts/ends (" + retreats.Count + "):");
        if (retreats.Count == 0) o.AppendLine("- none");
        foreach (var r in retreats) o.AppendLine("- " + r);
        o.AppendLine();
        var fin = st.Units.Where(u => u.Owner == ci).GroupBy(u => u.Tile).OrderBy(g => g.Key).ToList();
        o.AppendLine("Tile stacks at the end (tile: divisions / StackSoft / supplied):");
        foreach (var g in fin) o.AppendLine("- tile " + g.Key + ": " + g.Count() + " / " + sim.StackSoft(g.Key) + " / " + sim.Cache.IsSupplied(ci, g.Key) + (g.Count() > sim.StackSoft(g.Key) ? "  **OVER**" : ""));
        o.AppendLine();
        o.AppendLine("Food: balance per day " + Fx.Format(me.FoodBalance, 1) + ", stability " + Fx.Format(me.Stability * 100 / Fx.One, 0) + "%, money " + Fx.Format(me.Money, 0) + ", manpower " + me.Manpower);
        o.AppendLine();
    }

    /// <summary>What a food deficit does: per-region surplus table of every country on day 1, then the player's country over a year (population, manpower, stability, money).</summary>
    static void FoodSection(Database db, ScenarioDef sc, MapData map, string tag, StringBuilder o)
    {
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        var me = st.Countries.First(c => c.Tag == tag); int ci = me.Index; st.PlayerCountry = ci; me.IsAI = false; me.AutoCover = false;
        long perMillion = Fx.FromDouble(db.Rules.FoodPerMillionPeople);
        o.AppendLine("## Food");
        o.AppendLine();
        o.AppendLine("Rules: foodPerMillionPeople " + db.Rules.FoodPerMillionPeople + ", peoplePerFoodSurplus " + db.Rules.PeoplePerFoodSurplus + " (people per day per food point of the REGION's own surplus), popPerWorkedTile " + db.Rules.PopulationPerWorkedTile + ".");
        o.AppendLine();
        sim.Tick();
        o.AppendLine("Day 1, every country (balance = sum over regions of tile+building food minus 4/M people; deficits and surpluses of regions are NOT pooled):");
        o.AppendLine();
        o.AppendLine("| country | food balance/day | regions in deficit / total | sum of deficits | sum of surpluses | population | people/day (day 1) | % per year (day 1) | stability |");
        o.AppendLine("|---|---|---|---|---|---|---|---|---|");
        var startRegions = new Dictionary<int, List<int>>();   // country -> region indices owned on day 1 (for the one-year population table below)
        foreach (var c in st.Countries.Where(x => x.Alive))
        {
            long def = 0, sur = 0, pop = 0; int nd = 0, n = 0; var own = new List<int>();
            for (int ri = 0; ri < st.Regions.Count; ri++) { var r = st.Regions[ri]; if (r.Owner != c.Index) continue; n++; own.Add(ri); pop += r.Population; long x = r.FoodFx - Fx.Mul(perMillion, r.Population * Fx.One / 1000000); if (x < 0) { def += x; nd++; } else sur += x; }
            startRegions[c.Index] = own;
            var fr = Economy.Food(sim, c.Index);
            o.AppendLine("| " + c.Tag + " | " + Fx.Format(c.FoodBalance, 1) + " | " + nd + " / " + n + " | " + Fx.Format(def, 1) + " | " + Fx.Format(sur, 1) + " | " + pop + " | " + fr.PopChange + " | " + (pop > 0 ? (fr.PopChange * 365 * 10000 / pop / 100.0).ToString("0.00") : "0") + " % | " + (c.Stability / 10) + "% |");
        }
        o.AppendLine();
        var popDay1 = startRegions.ToDictionary(kv => kv.Key, kv => kv.Value.Sum(ri => st.Regions[ri].Population));
        long pop0 = st.Regions.Where(r => r.Owner == ci).Sum(r => r.Population), man0 = me.Manpower, stab0 = me.Stability;
        var trace = new List<string>();
        for (int d = 2; d <= 365; d++)
        {
            sim.Tick();
            if (d == 30 || d == 60 || d == 120 || d == 240 || d == 365)
            {
                long pop = st.Regions.Where(r => r.Owner == ci).Sum(r => r.Population);
                trace.Add("| " + d + " | " + Fx.Format(me.FoodBalance, 1) + " | " + pop + " | " + (pop - pop0) + " | " + me.Manpower + " | " + (me.Stability / 10) + "% | " + (sim.IsAtAnyWar(ci) ? "war" : "peace") + " | " + Fx.Format(me.Money, 0) + " |");
            }
        }
        o.AppendLine("Population of the regions each country owned on day 1, after 365 days of the same simulation (all other countries play as AI, wars included):");
        o.AppendLine();
        o.AppendLine("| country | population day 1 | after 365 days | change | % |");
        o.AppendLine("|---|---|---|---|---|");
        foreach (var kv in startRegions.OrderBy(k => k.Key))
        {
            long p0 = popDay1[kv.Key], p1 = kv.Value.Sum(ri => st.Regions[ri].Population);
            o.AppendLine("| " + st.Countries[kv.Key].Tag + " | " + p0 + " | " + p1 + " | " + (p1 - p0) + " | " + (p0 > 0 ? ((p1 - p0) * 10000 / p0 / 100.0).ToString("0.00") : "0") + " |");
        }
        o.AppendLine();
        o.AppendLine(tag + " over a year, doing nothing (population of own regions, manpower pool, stability):");
        o.AppendLine();
        o.AppendLine("| day | food/day | population | change since day 1 | manpower | stability | state | money |");
        o.AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (var t in trace) o.AppendLine(t);
        o.AppendLine();
        var rows = st.Regions.Where(r => r.Owner == ci).Select(r => new { r, x = r.FoodFx - Fx.Mul(perMillion, r.Population * Fx.One / 1000000) }).OrderBy(z => z.x).Take(5).ToList();
        o.AppendLine("Worst regions of " + tag + " now (region: food yield, eaten, balance, population): " + string.Join("; ", rows.Select(z => z.r.Id + ": " + Fx.Format(z.r.FoodFx, 1) + ", " + Fx.Format(Fx.Mul(perMillion, z.r.Population * Fx.One / 1000000), 1) + ", " + Fx.Format(z.x, 1) + ", " + z.r.Population)));
        o.AppendLine();
    }

    static int Pct(Simulation sim, UnitState u) { long m = Divisions.StatsOf(sim, u).MaxOrganization; return m <= 0 ? 0 : (int)(u.Organization * 100 / m); }

    static int BorderSize(Simulation sim, int ci, int nb)
    {
        var s = sim.State; int n = 0;
        for (int t = 0; t < s.Tiles.Length; t++)
        {
            if (s.Tiles[t].Controller != ci) continue;
            for (int k = 0; k < TileGraph.MaxDegree; k++) { int x = sim.Graph.Neighbor(t, k); if (x >= 0 && s.Tiles[x].Controller == nb) { n++; break; } }
        }
        return n;
    }

    /// <summary>The own tile next to the first neighbour (lowest tag index) that is nearest to the capital: what a player clicks when he wants "the army on the border".</summary>
    static int FirstBorderTile(Simulation sim, int ci, List<int> nbs)
    {
        var s = sim.State; int cap = s.Regions[s.Countries[ci].CapitalRegion].CityTile; int best = -1, bestD = int.MaxValue;
        foreach (int nb in nbs)
        {
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                if (s.Tiles[t].Controller != ci || !sim.CanEnter(ci, t)) continue;
                bool touch = false;
                for (int k = 0; k < TileGraph.MaxDegree && !touch; k++) { int x = sim.Graph.Neighbor(t, k); touch = x >= 0 && s.Tiles[x].Controller == nb; }
                if (!touch) continue;
                int dd = sim.Graph.Distance(cap, t);
                if (dd < bestD) { bestD = dd; best = t; }
            }
            if (best >= 0) return best;
        }
        return best;
    }
}
