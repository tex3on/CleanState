using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>The answer of <see cref="StretchSupply.BestPoint"/>: the own tile where one new supply point helps a stretch most.</summary>
    public sealed class SupplyFix
    {
        public int Tile = -1;        // best own tile for a new point (-1 = there is none)
        public int Covers;           // tiles of the stretch that are unsupplied now and would be supplied by a point there
        public long Cost;            // money (Fx)
        public int Unsupplied;       // tiles of the stretch without supply now
        public int Pending;          // of them: tiles a supply point that is already under construction will supply
        /// <summary>null = BuildSupplyPointCommand on Tile is valid. Else: nothing_to_fix (the stretch is fully supplied) · supply_unknown (no supply map yet, before the first day) ·
        /// supply_under_construction (a point on its way covers all of it) · no_supply_tile (no own tile whose range reaches it) · region_limit · country_limit · no_money
        /// (the last three are the keys of BuildSupplyPointCommand; Tile is still set so the UI can show what it would build).</summary>
        public string Error;
    }

    /// <summary>
    /// Supply of a border stretch: how many of its tiles have supply, where the divisions of an army stand along it (even spacing), and the best place for one new supply point.
    /// Pure functions of the state: the view, the commands and the tests all get the same answer.
    /// </summary>
    public static class StretchSupply
    {
        /// <summary>false before the first day (and right after a load): the supply map is derived data that the first tick computes, so "unsupplied" would be a lie.</summary>
        public static bool Known(Simulation sim) { return sim.Cache.SupplyReady; }

        public static int SuppliedCount(Simulation sim, int owner, IList<int> tiles)
        {
            int n = 0; foreach (int t in tiles) if (sim.Cache.IsSupplied(owner, t)) n++;
            return n;
        }

        public static List<int> UnsuppliedTiles(Simulation sim, int owner, IList<int> tiles)
        {
            var l = new List<int>(); foreach (int t in tiles) if (!sim.Cache.IsSupplied(owner, t)) l.Add(t);
            return l;
        }

        // ------------------------------------------------------------------ even spacing
        /// <summary>
        /// The tiles in the order a person walks along the line: from one end to the other. One end = the tile farthest (steps inside the set) from the lowest tile index
        /// (the lowest index wins a tie); then everything is ordered by steps from that end, the lowest tile index first. Tiles that are cut off from the rest come last.
        /// </summary>
        public static List<int> LineOrder(Simulation sim, IList<int> tiles)
        {
            var sorted = new List<int>(tiles); sorted.Sort();
            if (sorted.Count <= 2) return sorted;
            var set = new HashSet<int>(sorted);
            var d0 = BorderStretch.Distances(sim, set, sorted[0]);
            int end = sorted[0], best = 0;
            foreach (int t in sorted) { int d; if (d0.TryGetValue(t, out d) && d > best) { best = d; end = t; } }
            var d1 = BorderStretch.Distances(sim, set, end);
            sorted.Sort((a, b) =>
            {
                int da, db;
                if (!d1.TryGetValue(a, out da)) da = int.MaxValue;
                if (!d1.TryGetValue(b, out db)) db = int.MaxValue;
                int c = da.CompareTo(db); return c != 0 ? c : a.CompareTo(b);
            });
            return sorted;
        }

        /// <summary>
        /// Even spacing on a line of `cap.Length` usable tiles for `n` divisions: the i-th division gets tile floor((2i+1) * m / (2n)), the middle of the i-th of n equal parts
        /// (spacing = tiles / divisions, rounded down, so a tie always goes to the lower position on the line = the lower tile index of the line order).
        /// With more divisions than tiles every tile gets n/m of them, the remainder spread evenly. A tile never gets more than cap[j] (its soft stack limit);
        /// what does not fit is left out (the result is shorter than n). Returns the tile positions, non-decreasing.
        /// </summary>
        public static List<int> SpreadSlots(int[] cap, int n)
        {
            var res = new List<int>(); int m = cap.Length;
            if (m == 0 || n <= 0) return res;
            if (n <= m)
            {
                for (int i = 0; i < n; i++) res.Add((int)((2L * i + 1) * m / (2L * n)));
                return res;
            }
            int q = n / m, r = n % m; var count = new int[m]; int placed = 0;
            for (int j = 0; j < m; j++)
            {
                int extra = (int)(((long)(j + 1) * r) / m - ((long)j * r) / m);
                count[j] = q + extra; if (count[j] > cap[j]) count[j] = cap[j];
                placed += count[j];
            }
            for (int j = 0; j < m && placed < n; j++) { int add = cap[j] - count[j]; if (add > n - placed) add = n - placed; if (add > 0) { count[j] += add; placed += add; } }   // room that is left over takes the rest
            for (int j = 0; j < m; j++) for (int k = 0; k < count[j]; k++) res.Add(j);
            return res;
        }

        /// <summary>A terrain with at least this defence bonus (hills 0.35, mountains 0.75; forest 0.25 and marsh 0.2 do not count) is a tile worth holding.</summary>
        public const long HighDefenseFx = 300;

        /// <summary>
        /// How much a tile is worth holding, for choosing between near equals when the divisions of a line are spread out: a city 8, a supply hub 4, a port (coast) 2, high-defence terrain 1
        /// (added). A rail junction would count too, but rails exist only between regions (RegionLink), not on tiles.
        /// </summary>
        public static int Importance(Simulation sim, int tile)
        {
            var s = sim.State; var t = s.Tiles[tile]; int score = 0;
            if (t.Region >= 0 && s.Regions[t.Region].CityTile == tile) score += 8;
            if (sim.Cache.SupplyPointAt(tile) != null) score += 4;
            if (sim.Cache.IsCoast(tile)) score += 2;
            if (sim.Db.Terrains[t.Terrain].DefenseBonusFx >= HighDefenseFx) score += 1;
            return score;
        }

        /// <summary>
        /// Where each division of a direction should stand: unit id -> tile. The divisions are spread at equal intervals over the WHOLE line (supplied or not): with fewer divisions
        /// than tiles the i-th of n gets the middle of the i-th of n equal parts (SpreadSlots); each of those places is then moved to a better tile within one third of the spacing
        /// (spacing = tiles / divisions, rounded down), where better = a supplied tile first, then an important tile (Importance: city, supply hub, port, high defence), then the lowest
        /// tile index. The windows never overlap, so the order along the line is kept and two divisions never share a tile while a free tile exists. With more divisions than tiles every tile
        /// gets its share (SpreadSlots). A tile never gets more divisions than its soft stack limit leaves room for (divisions of other directions, armies and countries that stand
        /// there or head there take their share; a tile with enemies is not used). The i-th division along the line (by where it stands now, a division on its way counts at its
        /// destination, the lower unit id first) gets the i-th place, so nobody crosses anybody. Divisions without a place are not in the answer: they wait where they are.
        /// Divisions that cannot be ordered (battle, training, retreat) are not planned; they only take up room. Pure function of the state: nothing is stored.
        /// </summary>
        public static Dictionary<int, int> SpreadPlan(Simulation sim, DirectionState dir, int owner)
        {
            var plan = new Dictionary<int, int>(); var s = sim.State;
            var units = new List<UnitState>();
            foreach (var u in s.Units)
                if (u.Owner == owner && u.Direction == dir.Id && !u.Retreating && u.TrainingDays == 0 && u.BattleId == 0) units.Add(u);
            if (units.Count == 0) return plan;
            var planned = new HashSet<int>(); foreach (var u in units) planned.Add(u.Id);

            var line = LineOrder(sim, dir.Tiles); int m = line.Count;
            var lineIndex = new Dictionary<int, int>(); var room = new int[m];
            for (int i = 0; i < m; i++)
            {
                int t = line[i]; lineIndex[t] = i;
                if (MovementSystem.HasEnemies(sim, owner, t)) continue;
                int r = sim.StackSoft(t);
                foreach (var o in sim.Cache.UnitsAt(t)) if (!planned.Contains(o.Id) && o.Path.Count == 0) r--;                 // standing there and not ours to move
                foreach (var o in s.Units) if (!planned.Contains(o.Id) && o.Path.Count > 0 && o.Path[o.Path.Count - 1] == t) r--;   // on its way there
                room[i] = r > 0 ? r : 0;
            }
            int n = units.Count;
            var places = new List<int>();   // line positions, ascending
            if (n <= m)
            {
                int radius = (m / n) / 3;   // one third of the spacing
                var used = new HashSet<int>();
                for (int i = 0; i < n; i++)
                {
                    int p = (int)((2L * i + 1) * m / (2L * n)), pick = -1;
                    for (int j = System.Math.Max(0, p - radius); j <= System.Math.Min(m - 1, p + radius); j++)
                    {
                        if (room[j] <= 0 || used.Contains(j)) continue;
                        if (pick < 0 || Better(sim, owner, line[j], line[pick])) pick = j;
                    }
                    if (pick < 0)   // no usable tile in the window (enemies, no room): the nearest free usable tile along the line, the lower position on a tie
                        for (int d = 1; d < m && pick < 0; d++)
                        {
                            int lo = p - d, hi = p + d;
                            if (lo >= 0 && room[lo] > 0 && !used.Contains(lo)) pick = lo;
                            else if (hi < m && room[hi] > 0 && !used.Contains(hi)) pick = hi;
                        }
                    if (pick >= 0) { used.Add(pick); places.Add(pick); }
                }
                places.Sort();
            }
            else
            {
                var usable = new List<int>(); var cap = new List<int>();
                for (int i = 0; i < m; i++) if (room[i] > 0) { usable.Add(i); cap.Add(room[i]); }
                foreach (int slot in SpreadSlots(cap.ToArray(), n)) places.Add(usable[slot]);
            }
            if (places.Count == 0) return plan;
            units.Sort((a, b) => a.Id.CompareTo(b.Id));
            if (places.Count < units.Count) units.RemoveRange(places.Count, units.Count - places.Count);   // not enough room: the higher unit ids wait

            var pos = new Dictionary<int, int>();
            foreach (var u in units)
            {
                int at = u.Path.Count > 0 ? u.Path[u.Path.Count - 1] : u.Tile, p;
                if (!lineIndex.TryGetValue(at, out p))
                {
                    int bd = int.MaxValue; p = 0;   // not on the line: the nearest tile of it (the lower position wins a tie)
                    for (int i = 0; i < line.Count; i++) { int d = sim.Graph.Distance(line[i], at); if (d < bd) { bd = d; p = i; } }
                }
                pos[u.Id] = p;
            }
            units.Sort((a, b) => { int c = pos[a.Id].CompareTo(pos[b.Id]); return c != 0 ? c : a.Id.CompareTo(b.Id); });
            for (int i = 0; i < units.Count; i++) plan[units[i].Id] = line[places[i]];
            return plan;
        }

        /// <summary>Is `a` a better place to stand than `b`: supplied first, then more important, then the lower tile index.</summary>
        static bool Better(Simulation sim, int owner, int a, int b)
        {
            bool sa = sim.Cache.IsSupplied(owner, a), sb = sim.Cache.IsSupplied(owner, b);
            if (sa != sb) return sa;
            int ia = Importance(sim, a), ib = Importance(sim, b);
            if (ia != ib) return ia > ib;
            return a < b;
        }

        // ------------------------------------------------------------------ one new supply point
        /// <summary>Tiles a supply point at `source` would supply (same walk as SupplySystem: own or allied land, range in steps, rails cost nothing). The source is included.</summary>
        public static HashSet<int> Reach(Simulation sim, int owner, int source, int rangeSteps)
        {
            var s = sim.State; var db = sim.Db;
            var best = new Dictionary<int, int> { { source, rangeSteps * 1000 } };
            var queue = new Queue<int>(); queue.Enqueue(source);
            var reached = new HashSet<int>();
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue(); int remaining = best[cur];
                reached.Add(cur);
                if (remaining <= 0) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(cur, d);
                    if (nb < 0 || db.Terrains[s.Tiles[nb].Terrain].IsWater) continue;
                    int ctrl = s.Tiles[nb].Controller;
                    if (ctrl != owner && !(ctrl >= 0 && sim.Allied(owner, ctrl))) continue;
                    int nr = remaining - Logistics.SupplyStepCost(sim, cur, nb) * sim.Graph.StepDistance(cur, d);
                    if (nr < 0) continue;
                    int old; if (best.TryGetValue(nb, out old) && old >= nr) continue;
                    best[nb] = nr; queue.Enqueue(nb);
                }
            }
            return reached;
        }

        /// <summary>
        /// The best own tile for ONE new supply point to help `tiles` (a stretch or a direction): an own, controlled land tile without a point, in a region that still has room,
        /// whose range (base + development of ITS region, as the real point would get) reaches the most of the tiles that have no supply and none on its way. Ties: the lower tile index.
        /// The answer is advice only: nothing is built (BuildSupplyPointCommand does it, and validates again).
        /// </summary>
        public static SupplyFix BestPoint(Simulation sim, int owner, IList<int> tiles)
        {
            var s = sim.State; var rules = sim.Db.Rules; var fix = new SupplyFix { Cost = SupplyPointSystem.CostMoney(sim) };
            if (!Known(sim)) { fix.Error = "supply_unknown"; return fix; }
            var unsupplied = UnsuppliedTiles(sim, owner, tiles);
            fix.Unsupplied = unsupplied.Count;
            if (unsupplied.Count == 0) { fix.Error = "nothing_to_fix"; return fix; }

            var coming = new HashSet<int>();   // a point that is being built supplies its tiles in a few days: do not build a second one for them
            foreach (var sp in s.SupplyPoints)
                if (sp.Owner == owner && sp.DaysLeft > 0 && s.Tiles[sp.Tile].Controller == owner)
                    foreach (int t in Reach(sim, owner, sp.Tile, SupplyPointSystem.EffectiveRange(sim, sp))) coming.Add(t);
            var want = new List<int>(); foreach (int t in unsupplied) if (!coming.Contains(t)) want.Add(t);
            fix.Pending = unsupplied.Count - want.Count;
            if (want.Count == 0) { fix.Error = "supply_under_construction"; return fix; }

            int bonus = (int)(s.Countries[owner].Mod(Modifiers.SupplyRange) / Fx.One);
            int maxRange = rules.SupplyPointBaseRange + rules.SupplyPointMaxDevelopmentBonus + (bonus > 0 ? bonus : 0);
            int best = -1, bestCovers = 0; bool blocked = false;
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                var tile = s.Tiles[t];
                if (tile.Owner != owner || tile.Controller != owner || sim.Db.Terrains[tile.Terrain].IsWater || sim.Cache.SupplyPointAt(t) != null) continue;
                bool near = false; foreach (int w in want) if (t == w || sim.Graph.Distance(t, w) <= maxRange) { near = true; break; }
                if (!near) continue;
                var probe = new SupplyPointState { Tile = t, Owner = owner };
                var reach = Reach(sim, owner, t, SupplyPointSystem.EffectiveRange(sim, probe));
                int covers = 0; foreach (int w in want) if (reach.Contains(w)) covers++;
                if (covers == 0) continue;
                if (tile.Region >= 0 && SupplyPointSystem.CountInRegion(sim, tile.Region) >= rules.SupplyPointMaxPerRegion) { blocked = true; continue; }
                if (covers > bestCovers) { bestCovers = covers; best = t; }   // ascending tile order: the first of equals (the lower index) stays
            }
            if (best < 0) { fix.Error = blocked ? "region_limit" : "no_supply_tile"; return fix; }
            fix.Tile = best; fix.Covers = bestCovers;
            fix.Error = new BuildSupplyPointCommand { CountryIndex = owner, Tile = best }.Validate(sim);
            return fix;
        }
    }

    /// <summary>
    /// The warning for a manual order to a tile without supply (the order is NOT blocked: the player may want it). A division out of supply loses
    /// rules.outOfSupplyOrgLossPerDay organization a day (0 % after about 33 days at 3 a day), so the UI says so and marks the tile.
    /// Pure functions of the state, like StretchSupply: the view, the commands and the tests all get the same answer.
    /// </summary>
    public static class OrderSupply
    {
        /// <summary>
        /// True when a division standing on `tile` would be out of supply. Needs the supply map (false before the first day). SupplySystem counts a division as supplied
        /// when its tile OR a neighbouring tile has supply (u.Supplied), so a tile next to supply is NOT reported: that covers an own tile on the edge of a supplied area
        /// and ground the country does not hold yet (enemy land the order walks onto and captures: an ordinary advance over the border must not cry wolf).
        /// </summary>
        public static bool NoSupply(Simulation sim, int owner, int tile)
        {
            if (!StretchSupply.Known(sim) || tile < 0 || tile >= sim.State.Tiles.Length) return false;
            if (sim.Db.Terrains[sim.State.Tiles[tile].Terrain].IsWater || sim.Cache.IsSupplied(owner, tile)) return false;
            for (int d = 0; d < TileGraph.MaxDegree; d++) { int nb = sim.Graph.Neighbor(tile, d); if (nb >= 0 && sim.Cache.IsSupplied(owner, nb)) return false; }
            return true;
        }

        /// <summary>
        /// Call AFTER a MoveUnitsCommand of a human country succeeded: the distinct tiles (ascending) where the ordered divisions will stand (the end of their path, which
        /// can be shorter than the order when the advance rule cut it; a division that was already there stays there) and that have no supply. Empty for an AI country,
        /// before the supply map exists, and when every destination has supply.
        /// </summary>
        public static List<int> UnsuppliedEnds(Simulation sim, int owner, IList<int> unitIds)
        {
            var ends = new SortedSet<int>(); var s = sim.State;
            if (owner < 0 || owner >= s.Countries.Count || s.Countries[owner].IsAI || !StretchSupply.Known(sim)) return new List<int>();
            foreach (int id in unitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != owner || !u.Pinned || u.Retreating || u.TrainingDays > 0) continue;   // Pinned = it took this order
                int end = u.Path.Count > 0 ? u.Path[u.Path.Count - 1] : u.Tile;
                if (NoSupply(sim, owner, end)) ends.Add(end);
            }
            return new List<int>(ends);
        }

        /// <summary>Organization lost per day out of supply as the text shows it ("3", or "2.5" for a fractional rule).</summary>
        public static string OrgLossPerDay(Simulation sim)
        {
            long v = Fx.FromDouble(sim.Db.Rules.OutOfSupplyOrgLossPerDay);
            return v % Fx.One == 0 ? (v / Fx.One).ToString() : Fx.Format(v, 1);
        }
    }
}
