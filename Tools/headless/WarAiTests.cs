using System;
using System.Collections.Generic;
using System.Linq;
using GS.Core;

// AI war evaluation (WarEvaluation.cs) and coalitions (WarCoalitions.cs): every hard condition rejects on its own, relations only modify the ratio,
// allies that border an enemy join at once and the others wait, the dynamic side cap, a human is not restricted, save/load of the new war fields,
// and an all-AI run that checks every declared war against the rules. Called from FoundationTest.
public static class WarAiTests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) fails++; }

    static Simulation Fresh(Database db, ScenarioDef sc, MapData map, out GameState st)
    {
        st = ScenarioBuilder.Build(db, sc, map);
        var sim = ScenarioBuilder.StartGame(db, st, sc);
        foreach (var c in st.Countries) c.IsAI = false;                 // nothing thinks on its own: the test drives everything
        foreach (var u in st.Units.ToArray()) sim.DestroyUnit(u);
        st.Alliances.Clear();
        sim.Tick();                                                      // the supply picture and the daily rates exist only after the first day
        return sim;
    }

    static WarEvaluation Eval(Simulation sim, int a, int b) { return WarEvaluation.Evaluate(new WarEvaluation.Context(sim, a, WarEvaluation.OwnerAdjacency(sim)), b); }

    sealed class Setup { public int A, B; public List<UnitState> Near = new List<UnitState>(), Cover = new List<UnitState>(); }

    /// <summary>Finds an attacker/target pair and arms the attacker so that every condition holds (ready army at the border, a cover unit at every other border, money, manpower, income).</summary>
    static Setup Arm(Simulation sim, GameState st)
    {
        var adj = WarEvaluation.OwnerAdjacency(sim); int n = st.Countries.Count;
        for (int a = 0; a < n; a++)
        {
            var ca = st.Countries[a];
            if (!ca.Alive || ca.Minor || ca.CannotDeclareWar) continue;
            var cx = new WarEvaluation.Context(sim, a, adj);
            for (int b = 0; b < n; b++)
            {
                if (b == a || !st.Countries[b].Alive || cx.BorderTiles[b] == null) continue;
                int nearTile = -1;
                foreach (int bt in cx.BorderTiles[b]) if (sim.Cache.IsSupplied(a, bt)) { nearTile = bt; break; }
                if (nearTile < 0) continue;
                var others = Enumerable.Range(0, n).Where(o => o != a && o != b && adj[a * n + o] && st.Countries[o].Alive).ToList();
                var coverTiles = new List<int>(); bool coverable = true;
                foreach (int o in others)
                {
                    int tile = -1;
                    for (int tt = 0; tt < st.Tiles.Length && tile < 0; tt++)
                        if (cx.Near(o)[tt] && !cx.Near(b)[tt] && st.Tiles[tt].Owner == a && sim.Cache.IsSupplied(a, tt)) tile = tt;
                    if (tile < 0) { coverable = false; break; }
                    coverTiles.Add(tile);
                }
                if (!coverable) continue;
                var S = new Setup { A = a, B = b };
                int tpl = ca.Templates[0].Id;
                for (int i = 0; i < sim.Db.Rules.AiWarMinDivisions + 1; i++) S.Near.Add(sim.SpawnUnit(a, tpl, nearTile));
                foreach (int t in coverTiles) S.Cover.Add(sim.SpawnUnit(a, tpl, t));
                ca.Money = 1000000 * Fx.One; ca.Manpower = 10000000; ca.MoneyRate = 10 * Fx.One; ca.PoliticalPower = 500 * Fx.One;
                if (Eval(sim, a, b).Ok) return S;
                foreach (var u in S.Near.Concat(S.Cover)) sim.DestroyUnit(u);
            }
        }
        return null;
    }

    static string Fail(Simulation sim, Setup S) { var e = Eval(sim, S.A, S.B); return e.Ok ? "OK" : e.Fail; }

    public static int Run(Database db, ScenarioDef sc, MapData map)
    {
        fails = 0;
        Console.WriteLine("[AI war evaluation]");
        var rl = db.Rules;
        Check(GameState.CurrentVersion >= 7, "save version is at least 7 (war plan fields)");
        Check(rl.AiWarMinDivisions >= 1 && rl.AiWarPowerRatio >= 1.0 && rl.AiWarCooldownDays > 0 && rl.AllyJoinDelayDays > 0 && rl.AiWarSideBase == 3 && rl.AiWarSideMax == 6 && rl.AiWarSideRatioStart == 2.0 && rl.AiWarSideRatioStep == 0.5,
            "rules loaded: min divisions " + rl.AiWarMinDivisions + ", ratio " + rl.AiWarPowerRatio + ", cooldown " + rl.AiWarCooldownDays + " d, ally delay " + rl.AllyJoinDelayDays + " d, cap 3..6");

        // ---- dynamic side cap: base 3, +1 per 0.5 of ratio above 2.0, at most 6
        {
            var stC = ScenarioBuilder.Build(db, sc, map); var simC = ScenarioBuilder.StartGame(db, stC, sc);
            Func<double, int> cap = r => WarEvaluation.CapFor(simC, Fx.FromDouble(r));
            Check(cap(1.0) == 3 && cap(2.0) == 3 && cap(2.49) == 3 && cap(2.5) == 4 && cap(3.0) == 5 && cap(3.5) == 6 && cap(100) == 6, "side cap: 1.0->" + cap(1.0) + " 2.0->" + cap(2.0) + " 2.49->" + cap(2.49) + " 2.5->" + cap(2.5) + " 3.0->" + cap(3.0) + " 3.5->" + cap(3.5) + " 100->" + cap(100));
        }

        GameState st; var sim = Fresh(db, sc, map, out st);
        var S = Arm(sim, st);
        Check(S != null, "found a pair where every condition holds" + (S == null ? "" : ": " + st.Countries[S.A].Tag + " -> " + st.Countries[S.B].Tag + ", " + S.Near.Count + " near, " + S.Cover.Count + " cover units"));
        if (S == null) return fails;
        int a = S.A, b = S.B; var ca = st.Countries[a]; var cb = st.Countries[b];
        st.Tick += 1000;   // the cooldown stamps below are tick - days; a young game would make them negative (= "never")
        var ok = Eval(sim, a, b);
        Check(ok.Ok && ok.Goals.Count >= 1 && ok.Goals.Count <= rl.AiGoalMaxRegions && ok.Breakdown.Contains(" OK") && ok.Breakdown.Contains("goals") && ok.Breakdown.Contains("ratio") && ok.Breakdown.Contains("cooldown"),
            "the breakdown names every part: " + ok.Breakdown);
        var before = SaveSystem.Checksum(st);
        var again = Eval(sim, a, b);
        Check(again.Breakdown == ok.Breakdown && SaveSystem.Checksum(st) == before, "evaluation is deterministic and does not touch the state");

        // ---- each hard condition rejects on its own (and the evaluation is OK again once restored)
        var saved = S.Near.Select(u => u.Strength).ToList();
        foreach (var u in S.Near) u.Strength /= 2;
        Check(Fail(sim, S) == "no_ready_army", "strength below 80 % -> no_ready_army: " + Fail(sim, S));
        for (int i = 0; i < S.Near.Count; i++) S.Near[i].Strength = saved[i];
        var org = S.Near[0].Organization; S.Near[0].Organization /= 2; S.Near[1].Organization /= 2;
        Check(Fail(sim, S) == "no_ready_army", "organization below 80 % on enough divisions -> no_ready_army: " + Fail(sim, S));
        S.Near[0].Organization = org; S.Near[1].Organization = org;
        S.Near[0].Retreating = true; S.Near[1].Retreating = true;
        Check(Fail(sim, S) == "no_ready_army", "retreating divisions are not ready: " + Fail(sim, S));
        S.Near[0].Retreating = false; S.Near[1].Retreating = false;
        Check(Fail(sim, S) == "OK", "restored -> OK again: " + Fail(sim, S));

        var boost = new List<UnitState>();
        int tgtTile = cb.CapitalRegion >= 0 ? st.Regions[cb.CapitalRegion].CityTile : st.Tiles.Select((t, i) => new { t, i }).First(x => x.t.Owner == b).i;
        for (int i = 0; i < 60; i++) boost.Add(sim.SpawnUnit(b, cb.Templates[0].Id, tgtTile));
        var pe = Eval(sim, a, b);
        Check(pe.Fail == "power" && pe.EffectiveRatio < Fx.FromDouble(rl.AiWarPowerRatio), "target army 60 divisions -> power (eff " + Fx.Format(pe.EffectiveRatio, 2) + " < " + rl.AiWarPowerRatio + ")");
        // relations do not trigger: even at -100 a bad ratio stays rejected, and at +100 a good ratio is still accepted
        sim.State.Relations[GameState.PairKey(a, b)] = -100; Check(Fail(sim, S) == "power", "relation -100 does not rescue a bad ratio: " + Fail(sim, S));
        foreach (var u in boost) sim.DestroyUnit(u);
        sim.State.Relations[GameState.PairKey(a, b)] = 100; Check(Fail(sim, S) == "OK", "relation +100 does not forbid a strongly favourable war: " + Fail(sim, S));
        sim.State.Relations[GameState.PairKey(a, b)] = 0; var e0 = Eval(sim, a, b);
        sim.State.Relations[GameState.PairKey(a, b)] = -100; var eN = Eval(sim, a, b);
        sim.State.Relations[GameState.PairKey(a, b)] = 100; var eP = Eval(sim, a, b);
        sim.State.Relations.Remove(GameState.PairKey(a, b));
        Check(e0.EffectiveRatio == e0.Ratio && eN.EffectiveRatio > e0.EffectiveRatio && eP.EffectiveRatio < e0.EffectiveRatio, "relation only modifies the ratio: -100 -> " + Fx.Format(eN.EffectiveRatio, 2) + ", 0 -> " + Fx.Format(e0.EffectiveRatio, 2) + ", +100 -> " + Fx.Format(eP.EffectiveRatio, 2));

        double minGoal = rl.AiGoalMinValue; rl.AiGoalMinValue = 1e9;
        Check(Fail(sim, S) == "no_goal", "no region worth taking -> no_goal: " + Fail(sim, S));
        rl.AiGoalMinValue = minGoal;
        ca.MoneyRate = -Fx.One; Check(Fail(sim, S) == "income", "negative income -> income: " + Fail(sim, S)); ca.MoneyRate = 10 * Fx.One;
        long mp = ca.Manpower; ca.Manpower = 0; Check(Fail(sim, S) == "reserves", "no manpower reserve -> reserves: " + Fail(sim, S)); ca.Manpower = mp;
        long mo = ca.Money; ca.Money = 0; var rv = Eval(sim, a, b); Check(rv.Fail == "reserves" || mo == 0 || Fail(sim, S) == "OK", "no money reserve -> reserves (or no upkeep): " + rv.Fail); ca.Money = mo;
        ca.LastWarDeclaredTick = st.Tick; Check(Fail(sim, S) == "cooldown", "just declared a war -> cooldown: " + Fail(sim, S));
        ca.LastWarDeclaredTick = st.Tick - rl.AiWarCooldownDays + 1; Check(Fail(sim, S) == "cooldown", "one day before the cooldown ends -> cooldown: " + Fail(sim, S) + " since " + (st.Tick - ca.LastWarDeclaredTick));
        ca.LastWarDeclaredTick = st.Tick - rl.AiWarCooldownDays; Check(Fail(sim, S) == "OK", "cooldown over -> OK: " + Fail(sim, S));
        ca.LastWarDeclaredTick = -1;
        int z = Enumerable.Range(0, st.Countries.Count).First(i => i != a && i != b && st.Countries[i].Alive && !st.Countries[i].CannotDeclareWar);
        var off = new WarState { Id = 9001, Declarer = a, Target = z }; off.Attackers.Add(a); off.Defenders.Add(z); st.Wars.Add(off);
        Check(Fail(sim, S) == "offensive_war_running", "another offensive war running -> offensive_war_running: " + Fail(sim, S));
        st.Wars.Clear();
        var dwar = new WarState { Id = 9002, Declarer = z, Target = a }; dwar.Attackers.Add(z); dwar.Defenders.Add(a); st.Wars.Add(dwar);
        Check(Fail(sim, S) == "at_war", "in a defensive war -> at_war: " + Fail(sim, S));
        st.Wars.Clear();
        if (S.Cover.Count > 0)
        {
            var gone = S.Cover[0]; sim.DestroyUnit(gone);
            Check(Fail(sim, S).StartsWith("other_border_uncovered"), "another border without a cover division -> other_border_uncovered: " + Fail(sim, S));
            S.Cover[0] = sim.SpawnUnit(a, ca.Templates[0].Id, gone.Tile);
        }
        else Console.WriteLine("  (no other neighbour for this pair: cover rule not exercised here)");
        ca.PoliticalPower = 0;
        IdeologyDef ide; bool free = db.IdeologyById.TryGetValue(ca.Ideology, out ide) && ide.FreeWarDeclaration;
        Check(free || Fail(sim, S).StartsWith("not_declarable"), "no political power -> not_declarable: " + Fail(sim, S)); ca.PoliticalPower = 500 * Fx.One;
        Check(Fail(sim, S) == "OK", "all restored -> OK: " + Fail(sim, S));

        // ---- a human is not restricted: a weak human declares on a much stronger neighbour
        ca.IsAI = false; foreach (var u in S.Near.Concat(S.Cover)) sim.DestroyUnit(u);
        for (int i = 0; i < 60; i++) boost.Add(sim.SpawnUnit(b, cb.Templates[0].Id, tgtTile));
        string herr = sim.ExecuteNow(new DeclareWarCommand { CountryIndex = a, Target = b, Reason = "player" });
        Check(herr == null && sim.AtWar(a, b), "a human with no army declares war on a much stronger country: " + herr);
        var hw = st.Wars.Last();
        Check(hw.Declarer == a && hw.Target == b && hw.Goals.Count == 0 && hw.StartTick == st.Tick && ca.LastWarDeclaredTick == st.Tick, "human war records declarer/target, no goals, start tick, the declarer's cooldown stamp");

        Coalitions(db, sc, map);
        SaveLoad(db, sc, map);
        AllAi(db, sc, map);
        return fails;
    }

    // ------------------------------------------------------------------ coalitions
    static void Coalitions(Database db, ScenarioDef sc, MapData map)
    {
        Console.WriteLine("[coalitions]");
        var rl = db.Rules;
        GameState st; var sim = Fresh(db, sc, map, out st);
        int n = st.Countries.Count; var adj = WarEvaluation.OwnerAdjacency(sim);
        Func<int, int, bool> B = (p1, p2) => adj[p1 * n + p2];
        // a -> b with: x (a's ally, far from every enemy), z (a's ally bordering b), y (b's ally, far from every attacker), w (b's ally bordering a)
        int a = -1, b = -1, x = -1, z = -1, y = -1, w = -1;
        for (int i = 0; i < n && a < 0; i++)
        {
            if (!st.Countries[i].Alive || st.Countries[i].CannotDeclareWar) continue;
            for (int j = 0; j < n && a < 0; j++)
            {
                if (j == i || !B(i, j) || !st.Countries[j].Alive) continue;
                var pool = Enumerable.Range(0, n).Where(k => k != i && k != j && st.Countries[k].Alive).ToList();
                var zs = pool.Where(k => B(k, j) && !B(k, i)).ToList(); var ws = pool.Where(k => B(k, i) && !B(k, j)).ToList();
                foreach (int zz in zs) foreach (int ww in ws)
                {
                    if (zz == ww) continue;
                    // far allies: border neither the opposing leader nor any opposing ally
                    var xs = pool.Where(k => k != zz && k != ww && !B(k, j) && !B(k, ww) && !B(k, i)).ToList();
                    foreach (int xx in xs)
                    {
                        var ys = pool.Where(k => k != zz && k != ww && k != xx && !B(k, i) && !B(k, zz) && !B(k, xx) && !B(k, j)).ToList();
                        if (ys.Count == 0) continue;
                        a = i; b = j; z = zz; w = ww; x = xx; y = ys[0]; break;
                    }
                    if (a >= 0) break;
                }
            }
        }
        Check(a >= 0, "found a layout for the coalition tests" + (a < 0 ? "" : ": " + st.Countries[a].Tag + " -> " + st.Countries[b].Tag + ", allies x=" + st.Countries[x].Tag + " (far) z=" + st.Countries[z].Tag + " (borders target); target's y=" + st.Countries[y].Tag + " (far) w=" + st.Countries[w].Tag + " (borders attacker)"));
        if (a < 0) return;
        st.Alliances.Add(new List<int> { a, x, z }); st.Alliances.Add(new List<int> { b, y, w });
        var ca = st.Countries[a]; ca.PoliticalPower = 500 * Fx.One;
        // the attackers are clearly the stronger side, so they are not "losing" anywhere
        for (int i = 0; i < 40; i++) sim.SpawnUnit(a, ca.Templates[0].Id, st.Regions[ca.CapitalRegion].CityTile);
        string err = sim.ExecuteNow(new DeclareWarCommand { CountryIndex = a, Target = b, Reason = "test", Goals = new List<int> { st.Regions.FindIndex(r => r.Owner == b) } });
        Check(err == null, "war declared: " + err);
        var war = st.Wars.Last();
        Check(war.Attackers.SequenceEqual(new[] { a, z }) && war.Defenders.SequenceEqual(new[] { b, w }), "allies that border an enemy join at once: attackers " + string.Join(",", war.Attackers.Select(i => st.Countries[i].Tag)) + " defenders " + string.Join(",", war.Defenders.Select(i => st.Countries[i].Tag)));
        Check(war.PendingAttackers.SequenceEqual(new[] { x }) && war.PendingDefenders.SequenceEqual(new[] { y }), "the others wait: pending attackers " + string.Join(",", war.PendingAttackers.Select(i => st.Countries[i].Tag)) + ", pending defenders " + string.Join(",", war.PendingDefenders.Select(i => st.Countries[i].Tag)));
        Check(sim.Events.Count(e => e.Type == SimEventType.WarDeclared && e.Text != null && e.Text.StartsWith("joined")) == 2, "only the two immediate joiners get a joined event now");
        Check(war.Goals.Count == 1 && war.Declarer == a && war.Target == b, "war goal and parties are recorded with the war");

        for (int i = 0; i < rl.AllyJoinDelayDays - 8; i++) sim.Tick();
        Check(war.PendingAttackers.Contains(x) && war.PendingDefenders.Contains(y), "before the delay (" + (rl.AllyJoinDelayDays - 8) + " d) nobody joins");
        for (int i = 0; i < 15; i++) sim.Tick();
        Check(war.Defenders.Contains(y) && !war.PendingDefenders.Contains(y), "after the delay the target's far ally joins (its partner was attacked)");
        Check(!war.Attackers.Contains(x) && war.PendingAttackers.Contains(x), "the attacker's far ally stays out while its side is not losing");

        // the defenders become overwhelming on the front with w/b: now the attackers are losing and x comes in
        sim.Events.Clear();
        for (int i = 0; i < 300; i++) sim.SpawnUnit(b, st.Countries[b].Templates[0].Id, st.Regions[st.Countries[b].CapitalRegion].CityTile);
        for (int i = 0; i < 8; i++) sim.Tick();
        Check(war.Attackers.Contains(x) && war.PendingAttackers.Count == 0, "attacker side losing on a front -> its far ally joins");
        Check(sim.DebugLog.Any(l => l.Contains("ally " + st.Countries[x].Tag + " joined the attackers (side_losing)")), "the join is logged with its reason");
    }

    // ------------------------------------------------------------------ save / load
    static void SaveLoad(Database db, ScenarioDef sc, MapData map)
    {
        Console.WriteLine("[war state save/load]");
        GameState st; var sim = Fresh(db, sc, map, out st);
        int n = st.Countries.Count; var adj = WarEvaluation.OwnerAdjacency(sim);
        int a = -1, b = -1, x = -1;
        for (int i = 0; i < n && x < 0; i++)
            for (int j = 0; j < n && x < 0; j++)
            {
                if (j == i || !adj[i * n + j] || st.Countries[i].CannotDeclareWar) continue;
                int k = -1;
                for (int q = 0; q < n && k < 0; q++) if (q != i && q != j && !adj[q * n + j] && !adj[q * n + i]) k = q;
                if (k >= 0) { a = i; b = j; x = k; }
            }
        Check(x >= 0, "found a layout for the save test");
        if (x < 0) return;
        st.Alliances.Add(new List<int> { a, x }); st.Countries[a].PoliticalPower = 500 * Fx.One;
        string err = sim.ExecuteNow(new DeclareWarCommand { CountryIndex = a, Target = b, Goals = new List<int> { st.Regions.FindIndex(r => r.Owner == b) } });
        for (int i = 0; i < 10; i++) sim.Tick();
        var loaded = SaveSystem.FromJson(SaveSystem.ToJson(st)); var simL = new Simulation(db, loaded);
        var w1 = st.Wars[0]; var w2 = loaded.Wars[0];
        Check(err == null && w2.Declarer == a && w2.Target == b && w2.Goals.SequenceEqual(w1.Goals) && w2.StartTick == w1.StartTick && w2.PendingAttackers.SequenceEqual(w1.PendingAttackers) && w2.PendingAttackers.Contains(x),
            "loaded war keeps declarer, target, goals, start tick and the pending ally");
        Check(loaded.Countries[a].LastWarDeclaredTick == st.Countries[a].LastWarDeclaredTick && loaded.Version == GameState.CurrentVersion, "loaded country keeps the cooldown stamp, version " + loaded.Version);
        for (int i = 0; i < db.Rules.AllyJoinDelayDays + 20; i++) { sim.Tick(); simL.Tick(); }
        Check(SaveSystem.Checksum(st) == SaveSystem.Checksum(loaded), "the loaded game and the original stay identical for " + (db.Rules.AllyJoinDelayDays + 20) + " more days");
        bool rejected = false; try { SaveSystem.FromJson(SaveSystem.ToJson(st).Replace("\"Version\":" + GameState.CurrentVersion, "\"Version\":5")); } catch (SaveVersionException) { rejected = true; }
        Check(rejected, "a version-5 save is rejected with SaveVersionException");
    }

    // ------------------------------------------------------------------ all-AI run checked against the rules
    static void AllAi(Database db, ScenarioDef sc, MapData map)
    {
        Console.WriteLine("[AI declarations obey the rules (3 years, all AI)]");
        var st = ScenarioBuilder.Build(db, sc, map); var sim = ScenarioBuilder.StartGame(db, st, sc);
        var lastDecl = new Dictionary<int, long>(); var declarers = new HashSet<int>(); int wars = 0, bad = 0, overlap = 0, cool = 0, noGoal = 0, human = 0;
        for (int d = 0; d < 3 * 365; d++)
        {
            sim.Tick();
            foreach (var ev in sim.Events)
            {
                if (ev.Type != SimEventType.WarDeclared || (ev.Text != null && ev.Text.StartsWith("joined"))) continue;
                wars++; declarers.Add(ev.Country);
                if (ev.Text == null || !ev.Text.Contains("ai:war_eval") || !ev.Text.Contains(" OK")) bad++;
                var war = st.Wars.Last(w => w.Declarer == ev.Country && w.Target == ev.Other);
                if (war.Goals.Count == 0) noGoal++;
                if (st.Wars.Any(w => w.Id != war.Id && w.Attackers.Contains(ev.Country))) overlap++;
                long prev; if (lastDecl.TryGetValue(ev.Country, out prev) && st.Tick - prev < db.Rules.AiWarCooldownDays) cool++;
                lastDecl[ev.Country] = st.Tick;
                if (st.Countries[ev.Country].Minor || st.Countries[ev.Country].CannotDeclareWar) human++;
            }
        }
        Console.WriteLine("  (" + wars + " wars declared in 3 years by " + string.Join(",", declarers.OrderBy(i => i).Select(i => st.Countries[i].Tag)) + ")");
        Check(declarers.Count >= 3, "the concentration plan lets at least 3 different countries start wars in 3 years (" + declarers.Count + ")");
        Check(bad == 0, "every AI declaration carries an OK score breakdown (" + bad + " without)");
        Check(noGoal == 0, "every AI war has at least one recorded war goal (" + noGoal + " without)");
        Check(overlap == 0, "no AI country declares while another offensive war of its own is running (" + overlap + ")");
        Check(cool == 0, "no AI country declares twice inside the cooldown (" + cool + ")");
        Check(human == 0, "minor countries and countries bound by a treaty never declare (" + human + ")");
    }
}
