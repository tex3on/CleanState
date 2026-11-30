using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// AI concentration plan. The war evaluation asks for a ready army at the border of the target and a cover division at every other border.
    /// The peacetime AI used to spread its divisions over all borders, so almost nobody qualified. Now a country that has a best war target
    /// (every condition holds except the army layout, see WarEvaluation.PlanCandidate) keeps it in CountryState.WarPlanTarget and, over time,
    /// walks divisions to that border: first the ones that stand at no border at all, then surplus from its quietest borders, always leaving
    /// Rules.AiPlanGarrison (at least AiOtherBorderCover) divisions at every other non-allied border. Only a few divisions start walking per weekly think.
    /// Only commands-free state edits that the AI would also make with MoveUnitsCommand: paths over own-controlled tiles, to supplied tiles with room.
    /// Deterministic (no Rng), numbers from Rules (aiPlan* in rules.json via Tools/gen_data.py). The plan is saved (CountryState), the Near sets are derived.
    /// </summary>
    public static class WarPlan
    {
        /// <summary>
        /// Every 30 days (AISystem.ThinkDiplomacy), after all candidate targets were evaluated and none was Ok: keep, drop or pick the plan target.
        /// A plan that did not end in a war within AiPlanMaxDays is dropped and the country plans nothing for AiPlanCooldownDays.
        /// </summary>
        public static void Update(Simulation sim, CountryState c, List<WarEvaluation> evals)
        {
            var rules = sim.Db.Rules; long tick = sim.State.Tick;
            if (c.WarPlanTarget >= 0)
            {
                WarEvaluation cur = null;
                foreach (var e in evals) if (e.Target == c.WarPlanTarget) { cur = e; break; }
                if (cur == null || !cur.PlanCandidate) Clear(sim, c, "not_a_candidate_any_more");
                else if (tick - c.WarPlanSinceTick > rules.AiPlanMaxDays) { Clear(sim, c, "expired"); c.WarPlanBlockedUntil = tick + rules.AiPlanCooldownDays; }
            }
            if (c.WarPlanTarget < 0 && tick >= c.WarPlanBlockedUntil)
            {
                WarEvaluation best = null;
                foreach (var e in evals) if (e.PlanCandidate && (best == null || e.EffectiveRatio > best.EffectiveRatio)) best = e;
                if (best != null)
                {
                    c.WarPlanTarget = best.Target; c.WarPlanSinceTick = tick;
                    sim.Debug("plan " + c.Tag + " -> " + sim.State.Countries[best.Target].Tag + " (" + best.Fail + ", ratio " + Fx.Format(best.EffectiveRatio, 2) + ")");
                }
            }
        }

        public static void Clear(Simulation sim, CountryState c, string why)
        {
            if (c.WarPlanTarget < 0) return;
            sim.Debug("plan " + c.Tag + " -> " + sim.State.Countries[c.WarPlanTarget].Tag + " ends (" + why + ")");
            c.WarPlanTarget = -1; c.WarPlanSinceTick = 0;
        }

        /// <summary>
        /// Weekly, in peace, BEFORE the building queue is filled: makes sure the border of the target (and every border whose cover is missing) has supply
        /// (buys a supply point where no supplied own tile exists). Returns true when the treasury is short of the war reserve or of a needed supply point: the AI then
        /// does not queue new buildings this think (it saves money, like it buys supply points before the queue at war).
        /// </summary>
        public static bool Prepare(Simulation sim, CountryState c)
        {
            var s = sim.State; int a = c.Index; int n = s.Countries.Count;
            if (c.WarPlanTarget < 0 || sim.IsAtAnyWar(a)) return false;
            int target = c.WarPlanTarget;
            if (!s.Countries[target].Alive) return false;
            var cx = new WarEvaluation.Context(sim, a, WarEvaluation.OwnerAdjacency(sim));
            if (cx.BorderTiles[target] == null) return false;
            long needMoney, needManpower; WarEvaluation.Reserves(sim, a, out needMoney, out needManpower);
            bool saving = c.Money < needMoney || c.Manpower < needManpower;      // the evaluation wants a reserve of upkeep days: keep the treasury, build nothing new
            if (Supply(sim, c, target, cx.Near(target)) == 2) saving = true;
            for (int o = 0; o < n; o++)
            {
                if (o == a || o == target || cx.BorderTiles[o] == null || !s.Countries[o].Alive || sim.Allied(a, o)) continue;
                var near = cx.Near(o); bool any = false;
                foreach (var u in s.Units) if (u.Owner == a && near[u.Tile]) { any = true; break; }
                if (!any && Supply(sim, c, o, near) == 2) saving = true;       // an uncovered border needs a supplied tile for the cover division
            }
            return saving;
        }

        /// <summary>
        /// Weekly, in peace, for a country with a plan: sends up to AiPlanMovesPerThink divisions towards the target border (see the class comment).
        /// Returns the staging zone (tiles within AiWarBorderRadius of the target border) so the ordinary peacetime spreading leaves divisions there alone; null without a plan.
        /// </summary>
        public static bool[] Concentrate(Simulation sim, CountryState c)
        {
            var s = sim.State; var rules = sim.Db.Rules; int a = c.Index; int n = s.Countries.Count;
            if (c.WarPlanTarget < 0 || sim.IsAtAnyWar(a)) return null;
            int target = c.WarPlanTarget;
            if (!s.Countries[target].Alive) { Clear(sim, c, "target_gone"); return null; }
            var cx = new WarEvaluation.Context(sim, a, WarEvaluation.OwnerAdjacency(sim));
            if (cx.BorderTiles[target] == null) { Clear(sim, c, "no_border"); return null; }
            var nearT = cx.Near(target);

            // the other borders the evaluation wants covered (same set as WarEvaluation.Evaluate)
            var others = new List<int>();
            for (int o = 0; o < n; o++)
                if (o != a && o != target && cx.Adj[a * n + o] && s.Countries[o].Alive && !sim.Allied(a, o)) others.Add(o);

            // classify the divisions the way the evaluation counts them
            int have = 0;
            var cover = new int[n]; var donors = new List<UnitState>[n]; var free = new List<UnitState>(); var spare = new List<UnitState>();
            var reserved = new Dictionary<int, int>();
            foreach (var u in s.Units)
            {
                if (u.Owner != a) continue;
                if (u.Path.Count > 0) { int end = u.Path[u.Path.Count - 1]; int r; reserved.TryGetValue(end, out r); reserved[end] = r + 1; }
                bool movable = u.Path.Count == 0 && u.TrainingDays == 0 && !u.Retreating && u.BattleId == 0;
                if (nearT[u.Tile] && WarEvaluation.IsReady(sim, u)) { have++; if (movable) spare.Add(u); continue; }
                if (u.Path.Count > 0 && nearT[u.Path[u.Path.Count - 1]]) { have++; continue; }   // already on its way
                int home = -1;
                foreach (int o in others) if (cx.Near(o)[u.Tile]) { home = o; break; }
                if (home >= 0)
                {
                    cover[home]++;
                    if (movable) { if (donors[home] == null) donors[home] = new List<UnitState>(); donors[home].Add(u); }
                }
                else if (movable && !nearT[u.Tile]) free.Add(u);
            }

            // what is missing: the cover at other borders first (one division is cheap), then the ready army at the target border
            var gaps = new List<int>();
            foreach (int o in others) for (int k = cover[o]; k < rules.AiOtherBorderCover; k++) gaps.Add(o);
            int missing = rules.AiWarMinDivisions - have;
            if (gaps.Count == 0 && missing <= 0) return nearT;

            // donors in order: divisions at no border, then the surplus of the quietest borders (weakest neighbour first, ties by country index);
            // for a cover gap also the ready divisions beyond the needed army at the target border
            int garrison = rules.AiPlanGarrison > rules.AiOtherBorderCover ? rules.AiPlanGarrison : rules.AiOtherBorderCover;
            var order = new List<int>(others);
            order.Sort((x, y) => { int d = cx.Power(x).CompareTo(cx.Power(y)); return d != 0 ? d : x.CompareTo(y); });
            var used = new HashSet<int>(); var surplusLeft = new int[n];
            foreach (int o in others) surplusLeft[o] = cover[o] - garrison;
            int spareLeft = have - rules.AiWarMinDivisions;
            int moved = 0, budget = rules.AiPlanMovesPerThink;

            foreach (int gap in gaps)
            {
                if (moved >= budget) break;
                var gapNear = cx.Near(gap);
                UnitState pick = PickDonor(free, donors, order, surplusLeft, spare, ref spareLeft, used, gap);
                List<int> path = pick == null ? null : FindWalk(sim, a, gap, gapNear, pick.Tile, reserved);
                if (path == null || path.Count == 0)
                {
                    // nobody can walk there (a part of the country cut off by foreign land): raise the cover division on the spot
                    RecruitAt(sim, c, gapNear);
                    continue;
                }
                pick.Path = path; used.Add(pick.Id); moved++;
                int end = path[path.Count - 1]; int r; reserved.TryGetValue(end, out r); reserved[end] = r + 1;
            }
            for (int i = 0; i < missing && moved < budget; i++)
            {
                UnitState pick = PickDonor(free, donors, order, surplusLeft, null, ref spareLeft, used, -1);
                if (pick == null) break;
                var path = FindWalk(sim, a, target, nearT, pick.Tile, reserved);
                if (path == null || path.Count == 0) { used.Add(pick.Id); continue; }
                pick.Path = path; used.Add(pick.Id); moved++;
                int end = path[path.Count - 1]; int r; reserved.TryGetValue(end, out r); reserved[end] = r + 1;
            }
            return nearT;
        }

        /// <summary>Orders one division in an own, supplied region city inside `zone` (the usual recruitment command, no second order for a region that already has one).</summary>
        static void RecruitAt(Simulation sim, CountryState c, bool[] zone)
        {
            var s = sim.State;
            if (c.Recruitment.Count >= 3) return;
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                var r = s.Regions[ri];
                if (r.Owner != c.Index || r.Controller != c.Index || r.CityTile < 0 || !zone[r.CityTile] || !sim.Cache.IsSupplied(c.Index, r.CityTile)) continue;
                bool pending = false;
                foreach (var it in c.Recruitment) if (it.Region == ri) { pending = true; break; }
                if (pending) return;
                Divisions.EnsureDefaults(sim, c);
                int tpl = Divisions.BestTemplate(sim, c, (int)(s.Tick / 7));
                if (tpl >= 0) sim.ExecuteNow(new RecruitCommand { CountryIndex = c.Index, Region = ri, Template = tpl });
                return;
            }
        }

        /// <summary>Next donor: a free division, else the surplus of a quiet border (not `except`), else (cover gaps only) a spare ready division at the target border.</summary>
        static UnitState PickDonor(List<UnitState> free, List<UnitState>[] donors, List<int> order, int[] surplusLeft, List<UnitState> spare, ref int spareLeft, HashSet<int> used, int except)
        {
            foreach (var u in free) if (!used.Contains(u.Id)) return u;
            foreach (int o in order)
            {
                if (o == except || donors[o] == null || surplusLeft[o] <= 0) continue;
                foreach (var u in donors[o]) if (!used.Contains(u.Id)) { surplusLeft[o]--; return u; }
            }
            if (spare != null && spareLeft > 0)
                foreach (var u in spare) if (!used.Contains(u.Id)) { spareLeft--; return u; }
            return null;
        }

        /// <summary>
        /// A big country's border with the target is often outside its supply range (only the capital supplies in peace), so no division could stand there.
        /// If the zone has no supplied own tile and no supply point is being built in it, buy one on the city tile of an own region at that border (0 = nothing needed, 1 = bought or under way, 2 = cannot pay yet).
        /// Same command as the war AI uses (limits and money are checked by BuildSupplyPointCommand).
        /// </summary>
        static int Supply(Simulation sim, CountryState c, int target, bool[] nearT)
        {
            var s = sim.State; int a = c.Index; bool noMoney = false;
            for (int t = 0; t < s.Tiles.Length; t++)
                if (nearT[t] && s.Tiles[t].Controller == a && sim.Cache.IsSupplied(a, t)) return 0;
            foreach (var sp in s.SupplyPoints) if (sp.Owner == a && nearT[sp.Tile]) return 0;       // one is on its way
            for (int pass = 0; pass < 2; pass++)
                for (int ri = 0; ri < s.Regions.Count; ri++)
                {
                    var r = s.Regions[ri];
                    if (r.Owner != a || r.Controller != a || r.CityTile < 0 || !nearT[r.CityTile]) continue;
                    if (pass == 0 && !TouchesOwner(sim, r, target)) continue;    // first choice: a region that borders the target itself
                    string err = sim.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = a, Tile = r.CityTile });
                    if (err == null) return 1;
                    if (err == "no_money") noMoney = true;
                }
            return noMoney ? 2 : 0;
        }

        static bool TouchesOwner(Simulation sim, RegionState r, int owner)
        {
            foreach (int t in r.Tiles)
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(t, d);
                    if (nb >= 0 && sim.State.Tiles[nb].Owner == owner) return true;
                }
            return false;
        }

        /// <summary>Path over own-controlled tiles only (never foreign land in peace) to a supplied own tile with room: a tile touching the target first, else any tile of the staging zone.</summary>
        static List<int> FindWalk(Simulation sim, int a, int target, bool[] nearT, int from, Dictionary<int, int> reserved)
        {
            var s = sim.State;
            System.Func<int, bool> own = t => s.Tiles[t].Controller == a;
            System.Func<int, bool> room = t => { int r; reserved.TryGetValue(t, out r); return sim.Cache.UnitsAt(t).Count + r < sim.StackSoft(t); };
            System.Func<int, bool> touches = t =>
            {
                for (int d = 0; d < TileGraph.MaxDegree; d++) { int nb = sim.Graph.Neighbor(t, d); if (nb >= 0 && s.Tiles[nb].Owner == target) return true; }
                return false;
            };
            int steps = sim.Db.Rules.AiPlanWalkSteps;
            var path = sim.Paths.FindNearestWhere(a, from, t => own(t) && sim.Cache.IsSupplied(a, t) && room(t) && touches(t), steps, own);
            if (path == null) path = sim.Paths.FindNearestWhere(a, from, t => own(t) && sim.Cache.IsSupplied(a, t) && room(t) && nearT[t], steps, own);
            return path;
        }
    }
}
