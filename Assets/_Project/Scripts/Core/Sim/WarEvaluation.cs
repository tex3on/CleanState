using System.Collections.Generic;
using System.Text;

namespace GS.Core
{
    /// <summary>
    /// Deterministic "should the AI declare this war" evaluation (no random numbers). The AI declares only if EVERY hard condition holds:
    ///  a) a ready army near the target border, b) a power ratio, c) a war goal, d) sustainability (income, reserves, one offensive war at most,
    ///  other borders still covered), e) a cooldown since its last own war, plus a legal command and a coalition within the dynamic size cap.
    /// Relations are not a condition: they only move the power ratio a little (a hated target looks easier, a friendly one harder).
    /// Everything is Fx (no floats); numbers come from Rules (rules.json via Tools/gen_data.py). Nothing here writes to the state.
    /// </summary>
    public sealed class WarEvaluation
    {
        public int Attacker, Target;
        public bool Ok;
        /// <summary>Key of the first failed condition (null when Ok): not_declarable, cooldown, truce (a peace with the target is recent), at_war, no_ready_army, other_borders, income, reserves, power, no_goal, side_cap.</summary>
        public string Fail;
        /// <summary>Not Ok only because of the army layout (no_ready_army / other_border_uncovered) and possibly the money / manpower reserve: the target the concentration plan (WarPlan) can work towards (it also saves for the reserve).</summary>
        public bool PlanCandidate;
        public long OwnPower, TargetPower, Ratio, EffectiveRatio;     // Fx; ratio = own side / target side
        public int ReadyNear, ReadyNeeded;
        public List<int> Goals = new List<int>();
        public List<long> GoalValues = new List<long>();
        public List<int> Joiners = new List<int>();                    // allies of the attacker that join at once (they border an enemy)
        public int SideBordering, SideCap;
        public string Breakdown;                                       // the whole score for DeclareWarCommand.Reason / the debug log

        /// <summary>Per-attacker working data shared by the evaluations of all its candidate targets (borders, near-border sets, powers).</summary>
        public sealed class Context
        {
            public Simulation Sim; public int Attacker; public int N;
            public bool[] Adj;                       // country adjacency by tile owner, [a * N + b]
            public List<int>[] BorderTiles;          // [neighbour] own tiles touching it
            readonly bool[][] near; readonly long[] power;

            public Context(Simulation sim, int attacker, bool[] adj)
            {
                Sim = sim; Attacker = attacker; N = sim.State.Countries.Count; Adj = adj;
                near = new bool[N][]; power = new long[N];
                for (int i = 0; i < N; i++) power[i] = -1;
                BorderTiles = new List<int>[N];
                var s = sim.State;
                for (int t = 0; t < s.Tiles.Length; t++)
                {
                    if (s.Tiles[t].Owner != attacker) continue;
                    for (int d = 0; d < TileGraph.MaxDegree; d++)
                    {
                        int nb = sim.Graph.Neighbor(t, d);
                        if (nb < 0) continue;
                        int o = s.Tiles[nb].Owner;
                        if (o < 0 || o == attacker) continue;
                        if (BorderTiles[o] == null) BorderTiles[o] = new List<int>();
                        var l = BorderTiles[o];
                        if (l.Count == 0 || l[l.Count - 1] != t) l.Add(t);
                    }
                }
            }

            /// <summary>Tiles within AiWarBorderRadius steps of an own tile that touches `neighbour`.</summary>
            public bool[] Near(int neighbour)
            {
                if (near[neighbour] != null) return near[neighbour];
                int n = Sim.State.Tiles.Length; var set = new bool[n];
                var cur = new List<int>();
                if (BorderTiles[neighbour] != null) foreach (int t in BorderTiles[neighbour]) { set[t] = true; cur.Add(t); }
                for (int step = 0; step < Sim.Db.Rules.AiWarBorderRadius && cur.Count > 0; step++)
                {
                    var next = new List<int>();
                    foreach (int t in cur)
                        for (int d = 0; d < TileGraph.MaxDegree; d++)
                        {
                            int nb = Sim.Graph.Neighbor(t, d);
                            if (nb >= 0 && !set[nb]) { set[nb] = true; next.Add(nb); }
                        }
                    cur = next;
                }
                near[neighbour] = set;
                return set;
            }

            public long Power(int country)
            {
                if (power[country] < 0) power[country] = WarEvaluation.Power(Sim, country);
                return power[country];
            }
        }

        // ------------------------------------------------------------------ shared helpers
        /// <summary>Which countries touch which (by tile Owner), [a * N + b]. One pass over the map.</summary>
        public static bool[] OwnerAdjacency(Simulation sim)
        {
            var s = sim.State; int n = s.Countries.Count; var adj = new bool[n * n];
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                int o = s.Tiles[t].Owner; if (o < 0) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(t, d);
                    if (nb < 0) continue;
                    int o2 = s.Tiles[nb].Owner;
                    if (o2 >= 0 && o2 != o) adj[o * n + o2] = true;
                }
            }
            return adj;
        }

        /// <summary>Army power (attack x strength share, summed) plus the industrial base (construction + military production x AiIndustryPower). Fx, at least 1.0.</summary>
        public static long Power(Simulation sim, int country)
        {
            long army = 0;
            foreach (var u in sim.State.Units)
            {
                if (u.Owner != country) continue;
                var st = Divisions.StatsOf(sim, u);
                army += Fx.Mul(st.Attack, Fx.Div(u.Strength, st.MaxStrength));
            }
            var c = sim.State.Countries[country];
            long industry = Fx.Mul(c.ConstructionRate + c.MilitaryProductionRate, Fx.FromDouble(sim.Db.Rules.AiIndustryPower));
            long p = army + industry;
            return p < Fx.One ? Fx.One : p;
        }

        /// <summary>A division counts for the "ready army" condition: in supply, strength and organization at least AiWarReadyFraction of the maximum, not retreating, training or fighting.</summary>
        public static bool IsReady(Simulation sim, UnitState u)
        {
            if (u.Retreating || u.TrainingDays != 0 || u.BattleId != 0 || !sim.Cache.IsSupplied(u.Owner, u.Tile)) return false;
            var st = Divisions.StatsOf(sim, u); long ready = Fx.FromDouble(sim.Db.Rules.AiWarReadyFraction);
            return u.Strength >= Fx.Mul(st.MaxStrength, ready) && u.Organization >= Fx.Mul(st.MaxOrganization, ready);
        }

        /// <summary>Money and manpower a country must hold to start a war: AiWarReserveDays of division upkeep (money) and of replacements (manpower).</summary>
        public static void Reserves(Simulation sim, int country, out long needMoney, out long needManpower)
        {
            var rules = sim.Db.Rules; long upkeep = 0, manpowerUpkeep = 0; long mpw = Fx.FromDouble(rules.AiWarManpowerUpkeepPerDay);
            foreach (var u in sim.State.Units)
                if (u.Owner == country) { var st = Divisions.StatsOf(sim, u); manpowerUpkeep += st.Manpower * mpw; }
            upkeep = Economy.UnitUpkeep(sim, country);   // the real division upkeep (grows with army size and experience)
            needMoney = upkeep * rules.AiWarReserveDays; needManpower = manpowerUpkeep * rules.AiWarReserveDays / Fx.One;
        }

        /// <summary>Allies of `a` (everybody sharing an alliance with it), alive, not `exclude`, in alliance-list order, no duplicates.</summary>
        public static List<int> AlliesOf(Simulation sim, int a, int exclude)
        {
            var list = new List<int>();
            foreach (var al in sim.State.Alliances)
                if (al.Contains(a)) foreach (int m in al) if (m != a && m != exclude && !list.Contains(m) && sim.State.Countries[m].Alive) list.Add(m);
            return list;
        }

        static bool BordersAny(bool[] adj, int n, int country, List<int> others, int extra)
        {
            if (extra >= 0 && adj[country * n + extra]) return true;
            foreach (int e in others) if (adj[country * n + e]) return true;
            return false;
        }

        /// <summary>The two coalitions of a war `declarer` -> `target`: allies of each side (the attacker side keeps an ally of both) and who joins at once (borders any enemy).</summary>
        public static void Sides(Simulation sim, bool[] adj, int declarer, int target,
            out List<int> attAllies, out List<int> defAllies, out List<int> attNow, out List<int> defNow)
        {
            int n = sim.State.Countries.Count;
            attAllies = AlliesOf(sim, declarer, target);
            defAllies = new List<int>();
            foreach (int m in AlliesOf(sim, target, declarer)) if (!attAllies.Contains(m)) defAllies.Add(m);
            attNow = new List<int>(); defNow = new List<int>();
            foreach (int m in attAllies) if (BordersAny(adj, n, m, defAllies, target)) attNow.Add(m);
            foreach (int m in defAllies) if (BordersAny(adj, n, m, attAllies, declarer)) defNow.Add(m);
        }

        /// <summary>Attacking side size cap: base, +1 per RatioStep of power ratio above RatioStart, at most Max.</summary>
        public static int CapFor(Simulation sim, long ratio)
        {
            var r = sim.Db.Rules;
            long start = Fx.FromDouble(r.AiWarSideRatioStart), step = Fx.FromDouble(r.AiWarSideRatioStep);
            int cap = r.AiWarSideBase;
            if (ratio > start && step > 0) cap += (int)((ratio - start) / step);
            return cap > r.AiWarSideMax ? r.AiWarSideMax : cap;
        }

        /// <summary>What a region is worth as a war goal (Fx): development, big city, resource tiles, population, weights from Rules.</summary>
        public static long RegionValue(Simulation sim, RegionState r)
        {
            var rules = sim.Db.Rules; int res = 0;
            foreach (int t in r.Tiles) if (sim.State.Tiles[t].Resource >= 0) res++;
            return r.Development * Fx.FromDouble(rules.AiGoalDevWeight) + (r.BigCity ? Fx.FromDouble(rules.AiGoalCityBonus) : 0)
                + res * Fx.FromDouble(rules.AiGoalResourceWeight) + (r.Population / 1000) * Fx.FromDouble(rules.AiGoalPopWeight);
        }

        // ------------------------------------------------------------------ the evaluation
        public static WarEvaluation Evaluate(Context cx, int target)
        {
            var sim = cx.Sim; var s = sim.State; var rules = sim.Db.Rules;
            int a = cx.Attacker; var c = s.Countries[a]; int n = cx.N;
            var ev = new WarEvaluation { Attacker = a, Target = target, ReadyNeeded = rules.AiWarMinDivisions };
            var sb = new StringBuilder();
            sb.Append("ai:war_eval ").Append(c.Tag).Append("->").Append(s.Countries[target].Tag);

            // ---- coalitions and power (b)
            List<int> attAllies, defAllies, attNow, defNow;
            Sides(sim, cx.Adj, a, target, out attAllies, out defAllies, out attNow, out defNow);
            ev.Joiners = attNow;
            long own = cx.Power(a), ownAllies = 0, theirs = cx.Power(target), theirAllies = 0;
            foreach (int m in attNow) ownAllies += cx.Power(m);
            foreach (int m in defAllies) theirAllies += cx.Power(m);      // the whole defending coalition counts: the delayed ones come when their partner was attacked
            ev.OwnPower = own + ownAllies; ev.TargetPower = theirs + theirAllies;
            ev.Ratio = Fx.Div(ev.OwnPower, ev.TargetPower);
            int rel = sim.Relation(a, target);
            long relMod = Fx.Clamp(Fx.FromDouble(-rel * rules.AiRelationWeight), -Fx.FromDouble(rules.AiRelationModMax), Fx.FromDouble(rules.AiRelationModMax));
            ev.EffectiveRatio = Fx.Mul(ev.Ratio, Fx.One + relMod);
            long needRatio = Fx.FromDouble(rules.AiWarPowerRatio);

            // ---- a) ready army near the target border; other borders keep their cover (d)
            var nearT = cx.Near(target);
            var others = new List<int>();
            for (int o = 0; o < n; o++)
                if (o != a && o != target && cx.Adj[a * n + o] && s.Countries[o].Alive && !sim.Allied(a, o)) others.Add(o);
            int readyNear = 0; var cover = new int[n];
            foreach (var u in s.Units)
            {
                if (u.Owner != a) continue;
                if (IsReady(sim, u) && nearT[u.Tile]) { readyNear++; continue; }
                foreach (int o in others) if (cx.Near(o)[u.Tile]) { cover[o]++; break; }
            }
            ev.ReadyNear = readyNear;
            string uncovered = null;
            foreach (int o in others) if (cover[o] < rules.AiOtherBorderCover) { uncovered = s.Countries[o].Tag; break; }

            // ---- c) war goal: regions of the target next to our border, worth taking
            var cand = new List<int>(); var candVal = new List<long>();
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                var r = s.Regions[ri];
                if (r.Owner != target) continue;
                bool touches = false;
                foreach (int t in r.Tiles) if (nearT[t]) { touches = true; break; }
                if (!touches) continue;
                long v = RegionValue(sim, r);
                if (v < Fx.FromDouble(rules.AiGoalMinValue)) continue;
                int at = cand.Count; while (at > 0 && candVal[at - 1] < v) at--;      // insertion keeps the best first; ties stay in region order
                cand.Insert(at, ri); candVal.Insert(at, v);
            }
            for (int i = 0; i < cand.Count && i < rules.AiGoalMaxRegions; i++) { ev.Goals.Add(cand[i]); ev.GoalValues.Add(candVal[i]); }

            // ---- d) sustainability: income, reserves for AiWarReserveDays of upkeep, a single offensive war
            long needMoney, needManpower; Reserves(sim, a, out needMoney, out needManpower);
            bool offensive = false, defensive = false;
            foreach (var w in s.Wars) { if (w.Attackers.Contains(a)) offensive = true; else if (w.Defenders.Contains(a)) defensive = true; }
            long sinceLast = c.LastWarDeclaredTick < 0 ? long.MaxValue : s.Tick - c.LastWarDeclaredTick;

            // ---- side cap (members bordering the target: the declarer and the allies that join at once and border the target itself)
            ev.SideBordering = 1;
            foreach (int m in attNow) if (cx.Adj[m * n + target]) ev.SideBordering++;
            ev.SideCap = CapFor(sim, ev.Ratio);

            var cmd = new DeclareWarCommand { CountryIndex = a, Target = target };
            string legal = cmd.Validate(sim);

            // ---- first failing condition, in order of how cheap and how fundamental it is
            string fail = null;
            if (legal != null) fail = "not_declarable:" + legal;
            else if (sinceLast < rules.AiWarCooldownDays) fail = "cooldown";
            else if (sim.Truce(a, target)) fail = "truce";
            else if (offensive) fail = "offensive_war_running";
            else if (defensive) fail = "at_war";
            else if (readyNear < rules.AiWarMinDivisions) fail = "no_ready_army";
            else if (uncovered != null) fail = "other_border_uncovered:" + uncovered;
            else if (c.MoneyRate <= 0) fail = "income";
            else if (c.Money < needMoney || c.Manpower < needManpower) fail = "reserves";
            else if (ev.EffectiveRatio < needRatio) fail = "power";
            else if (ev.Goals.Count == 0) fail = "no_goal";
            else if (ev.SideBordering > ev.SideCap) fail = "side_cap";
            ev.Fail = fail; ev.Ok = fail == null;

            // a plan candidate: everything holds except the army layout (ready divisions at this border / cover at the others), which massing divisions can fix
            string otherFail = null;
            if (legal != null) otherFail = legal;
            else if (sinceLast < rules.AiWarCooldownDays) otherFail = "cooldown";
            else if (sim.Truce(a, target)) otherFail = "truce";
            else if (offensive || defensive) otherFail = "at_war";
            else if (c.MoneyRate <= 0) otherFail = "income";
            else if (ev.EffectiveRatio < needRatio) otherFail = "power";
            else if (ev.Goals.Count == 0) otherFail = "no_goal";
            else if (ev.SideBordering > ev.SideCap) otherFail = "side_cap";
            // (reserves are not a plan blocker: a country with a plan saves money, see WarPlan.Prepare)
            ev.PlanCandidate = !ev.Ok && otherFail == null;

            // ---- the whole breakdown (also for rejected candidates; the AI only logs the chosen one)
            sb.Append(ev.Ok ? " OK" : " REJECT:" + fail);
            sb.Append(" | ready ").Append(readyNear).Append('/').Append(rules.AiWarMinDivisions).Append(" near border");
            sb.Append(" | power ").Append(Fx.Format(ev.OwnPower)).Append(" (own ").Append(Fx.Format(own)).Append(" + allies ").Append(Fx.Format(ownAllies)).Append(")");
            sb.Append(" vs ").Append(Fx.Format(ev.TargetPower)).Append(" (target ").Append(Fx.Format(theirs)).Append(" + allies ").Append(Fx.Format(theirAllies)).Append(")");
            sb.Append(" ratio ").Append(Fx.Format(ev.Ratio, 2)).Append(" rel ").Append(rel).Append(" mod ").Append(Fx.Format(relMod, 2)).Append(" eff ").Append(Fx.Format(ev.EffectiveRatio, 2)).Append(" need ").Append(Fx.Format(needRatio, 2));
            sb.Append(" | goals");
            if (ev.Goals.Count == 0) sb.Append(" none");
            for (int i = 0; i < ev.Goals.Count; i++) sb.Append(i == 0 ? " " : ",").Append(s.Regions[ev.Goals[i]].Id).Append('(').Append(Fx.Format(ev.GoalValues[i], 0)).Append(')');
            sb.Append(" | income ").Append(Fx.Format(c.MoneyRate)).Append(" money ").Append(Fx.Format(c.Money, 0)).Append('/').Append(Fx.Format(needMoney, 0));
            sb.Append(" manpower ").Append(c.Manpower).Append('/').Append(needManpower);
            sb.Append(" | wars off=").Append(offensive ? "yes" : "no").Append(" def=").Append(defensive ? "yes" : "no");
            sb.Append(" cooldown ").Append(sinceLast == long.MaxValue ? "none" : sinceLast + "d/" + rules.AiWarCooldownDays + "d");
            sb.Append(" | other borders ").Append(uncovered == null ? "covered" : "uncovered " + uncovered);
            sb.Append(" | side ").Append(ev.SideBordering).Append(" cap ").Append(ev.SideCap).Append(" allies now ").Append(attNow.Count).Append('/').Append(attAllies.Count);
            ev.Breakdown = sb.ToString();
            return ev;
        }
    }
}
