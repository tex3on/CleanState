using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Minimal fog of war: you see enemy divisions within VisionRange hexes of your divisions or next to your land.
    /// Everything else is a deterministic estimate with ±EstimateError noise (changes every 10 days, same on all machines).
    /// </summary>
    public static class Fog
    {
        public struct Estimate { public int Visible, Hidden; public int Total { get { return Visible + Hidden; } } public bool Exact { get { return Hidden == 0; } } }

        public static bool IsVisible(Simulation sim, int observer, int tile)
        {
            var s = sim.State; int range = sim.Db.Rules.VisionRange;
            for (int d = 0; d < TileGraph.MaxDegree; d++) { int nb = sim.Graph.Neighbor(tile, d); if (nb >= 0 && s.Tiles[nb].Controller == observer) return true; }
            foreach (var u in s.Units) if (u.Owner == observer && sim.Graph.Distance(u.Tile, tile) <= range) return true;
            return false;
        }

        /// <summary>Divisions of countries at war with `observer` standing on `tiles` (visible ones exact, hidden ones estimated).</summary>
        public static Estimate EnemiesOn(Simulation sim, int observer, ICollection<int> tiles, int salt)
        {
            var s = sim.State; var e = new Estimate(); int hidden = 0;
            foreach (int t in tiles)
                foreach (var u in sim.Cache.UnitsAt(t))
                {
                    if (!sim.AtWar(observer, u.Owner)) continue;
                    if (IsVisible(sim, observer, t)) e.Visible++; else hidden++;
                }
            if (hidden > 0)
            {
                long h = Hash((int)(s.Tick / 10), salt, observer);
                long noise = (h % 2001) - 1000;                                    // -1000..1000
                long err = noise * Fx.FromDouble(sim.Db.Rules.EstimateError) / 1000;  // ± EstimateError in milli
                e.Hidden = (int)((hidden * (1000 + err) + 500) / 1000);
                if (e.Hidden < 0) e.Hidden = 0;
            }
            return e;
        }

        static long Hash(int a, int b, int c)
        {
            ulong x = 1469598103934665603UL;
            x = (x ^ (ulong)a) * 1099511628211UL; x = (x ^ (ulong)b) * 1099511628211UL; x = (x ^ (ulong)c) * 1099511628211UL;
            x ^= x >> 29;
            return (long)(x % 1000003UL);
        }
    }

    /// <summary>
    /// HoI4-style fronts: auto-created along every war border; the player (or AI) draws directions on them
    /// (border segment + target region), marks at most one main operation per front, and divisions are distributed automatically
    /// by threat and terrain (manual pins override).
    /// </summary>
    public sealed class FrontSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            if (s.Tick % rules.FrontRefreshDays == 0) Refresh(sim, true);
            else EnsureFresh(sim);   // derived caches only (never touches the state off-schedule): rebuilt after a load and whenever a tile changed hands or a war started/ended
            if (s.Tick % rules.FrontOrderDays == 1) { DistributeAndOrder(sim); ShedOverfull(sim); }
        }

        /// <summary>
        /// Idle divisions above the soft stack limit of their tile walk to the nearest own, supplied tile with room, at most Rules.StackShedMaxSteps steps away.
        /// Balance report P3: 84 % of the remaining stuck division-days were divisions with an order waiting at the hard cap of a tile that only idle divisions
        /// (no order, so nobody ever leaves) filled: a permanent standoff, not a queue.
        /// Who moves: the lowest unit id first, as many as it takes to bring the tile back to its soft limit. Never a division with a manual order (Pinned), in
        /// training, retreating, in a battle, defending a tile that is being attacked, or one nobody manages (a human country without auto-cover, unless the division
        /// sits on a direction). The destination is an own, supplied tile without enemies that has room counting divisions already on their way; the way never
        /// captures a tile (Advance.SafePath), so the front line is not crossed and the advance rule is not touched.
        /// </summary>
        public static void ShedOverfull(Simulation sim)
        {
            var s = sim.State;
            int maxSteps = sim.Db.Rules.StackShedMaxSteps;
            if (maxSteps <= 0) return;
            var arriving = new Dictionary<int, int>();   // divisions on their way to a tile (any owner: they all count against the soft limit)
            foreach (var o in s.Units) if (o.Path.Count > 0) { int end = o.Path[o.Path.Count - 1]; int n; arriving.TryGetValue(end, out n); arriving[end] = n + 1; }
            var units = new List<UnitState>(s.Units);
            units.Sort((x, y) => x.Id.CompareTo(y.Id));
            foreach (var u in units)
            {
                if (u.Owner < 0 || u.Path.Count > 0 || u.Pinned || u.BattleId != 0 || u.TrainingDays > 0 || u.Retreating) continue;
                var c = s.Countries[u.Owner];
                if (!c.Alive || !(c.IsAI || c.AutoCover || u.Direction != 0)) continue;
                int tile = u.Tile;
                var here = sim.Cache.UnitsAt(tile);
                if (here.Count <= sim.StackSoft(tile)) continue;
                int staying = 0; foreach (var o in here) if (o.Path.Count == 0) staying++;   // a division with a path (also one sent a moment ago) is about to leave anyway
                if (staying <= sim.StackSoft(tile)) continue;
                if (CombatSystem.IsDefending(sim, u)) continue;   // an attacked tile keeps its defenders
                int owner = u.Owner;
                var path = Advance.SafePath(sim, u, t =>
                {
                    if (s.Tiles[t].Controller != owner || !sim.Cache.IsSupplied(owner, t) || MovementSystem.HasEnemies(sim, owner, t)) return false;
                    int coming; arriving.TryGetValue(t, out coming);
                    return sim.Cache.UnitsAt(t).Count + coming < sim.StackSoft(t);
                }, maxSteps);
                if (path == null || path.Count == 0) continue;
                u.Path = path; u.MoveProgress = 0;
                int dest = path[path.Count - 1]; int k; arriving.TryGetValue(dest, out k); arriving[dest] = k + 1;
            }
        }

        /// <summary>
        /// Segments/BorderOf are derived from the state. They must be exactly what a fresh load would compute, otherwise a continuous game and a
        /// loaded one decide differently (the cache used to go stale for up to 5 days between scheduled refreshes).
        /// </summary>
        public static void EnsureFresh(Simulation sim) { if (sim.Cache.FrontsDirty) Refresh(sim, false); }

        // ------------------------------------------------------------------ fronts follow wars
        /// <param name="mutate">false = only rebuild the derived caches (segments, borders). The state changes only on the fixed schedule so saves stay in sync.</param>
        public static void Refresh(Simulation sim, bool mutate = true)
        {
            var s = sim.State;
            sim.Cache.FrontsDirty = false;
            var borders = new Dictionary<long, List<int>>();
            var standing = new HashSet<long>();
            foreach (var sf in s.Fronts) if (sf.Standing) standing.Add((long)sf.Owner * 1000 + sf.Enemy);
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                int a = s.Tiles[t].Controller;
                if (a < 0) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(t, d);
                    if (nb < 0) continue;
                    int b = s.Tiles[nb].Controller;
                    if (b < 0 || b == a) continue;
                    long key = (long)a * 1000 + b;
                    if (!standing.Contains(key) && !sim.AtWar(a, b)) continue;   // a front exists for a war border or a standing front
                    List<int> l; if (!borders.TryGetValue(key, out l)) { l = new List<int>(); borders[key] = l; }
                    if (l.Count == 0 || l[l.Count - 1] != t) l.Add(t);
                }
            }

            if (mutate)
            {
                // drop fronts of finished wars
                for (int i = s.Fronts.Count - 1; i >= 0; i--)
                {
                    var fr = s.Fronts[i];
                    bool war = sim.AtWar(fr.Owner, fr.Enemy);
                    bool keep = war || (fr.Standing && s.Countries[fr.Enemy].Alive && s.Countries[fr.Owner].Alive);   // a standing front survives peace
                    if (!keep) { ReleaseUnits(sim, fr); s.Fronts.RemoveAt(i); }
                    else if (!war) foreach (var pd in fr.Directions) { pd.Mode = 0; }   // peace: Hold only
                }

                // create fronts for new borders (stable order: sorted keys)
                var keys = new List<long>(borders.Keys); keys.Sort();
                foreach (long key in keys)
                {
                    int a = (int)(key / 1000), b = (int)(key % 1000);
                    if (FindFront(sim, a, b) == null) s.Fronts.Add(new FrontState { Id = s.NextFrontId++, Owner = a, Enemy = b });
                }
            }

            sim.Cache.Segments.Clear();
            sim.Cache.BorderOf.Clear();
            foreach (var f in s.Fronts)
            {
                List<int> border;
                if (!borders.TryGetValue((long)f.Owner * 1000 + f.Enemy, out border)) border = new List<int>();
                var set = new HashSet<int>(border);
                sim.Cache.BorderOf[f.Id] = set;
                sim.Cache.Segments[f.Id] = Components(sim, border, set);

                if (!mutate) continue;
                // directions keep only still-existing border hexes
                for (int i = f.Directions.Count - 1; i >= 0; i--)
                {
                    var dir = f.Directions[i];
                    dir.Tiles.RemoveAll(t => !set.Contains(t));
                    if (dir.Tiles.Count == 0) { ClearDirection(sim, dir.Id); f.Directions.RemoveAt(i); continue; }
                    if (dir.Main && CanBeMain(sim, f, dir, true) != null) dir.Main = false;
                }
            }
        }

        static void ReleaseUnits(Simulation sim, FrontState f)
        {
            foreach (var d in f.Directions) ClearDirection(sim, d.Id);
        }

        static void ClearDirection(Simulation sim, int dirId)
        {
            foreach (var u in sim.State.Units) if (u.Direction == dirId) u.Direction = 0;
        }

        public static FrontState FindFront(Simulation sim, int owner, int enemy)
        {
            foreach (var f in sim.State.Fronts) if (f.Owner == owner && f.Enemy == enemy) return f;
            return null;
        }

        public static FrontState FrontById(Simulation sim, int id)
        {
            foreach (var f in sim.State.Fronts) if (f.Id == id) return f;
            return null;
        }

        public static DirectionState DirectionById(Simulation sim, int id, out FrontState front)
        {
            foreach (var f in sim.State.Fronts)
                foreach (var d in f.Directions) if (d.Id == id) { front = f; return d; }
            front = null; return null;
        }

        /// <summary>Connected groups of border hexes, each listed in BFS order (so chunks of a segment are contiguous).</summary>
        public static List<List<int>> Components(Simulation sim, List<int> border, HashSet<int> set)
        {
            var result = new List<List<int>>();
            var seen = new HashSet<int>();
            var sorted = new List<int>(border); sorted.Sort();
            foreach (int start in sorted)
            {
                if (!seen.Add(start)) continue;
                var comp = new List<int> { start };
                for (int i = 0; i < comp.Count; i++)
                    for (int d = 0; d < TileGraph.MaxDegree; d++)
                    {
                        int nb = sim.Graph.Neighbor(comp[i], d);
                        if (nb >= 0 && set.Contains(nb) && seen.Add(nb)) comp.Add(nb);
                    }
                result.Add(comp);
            }
            return result;
        }

        // ------------------------------------------------------------------ directions: width, enemy estimate, main operation rule
        /// <summary>Front width in "standard tile" equivalents (Fx): sum of sqrt(area) of the border tiles, so big tiles count more than small ones.</summary>
        public static long WidthFx(Simulation sim, DirectionState d)
        {
            long w = 0; foreach (int t in d.Tiles) w += sim.Graph.Frontage(t);
            return w;
        }
        public static int Width(Simulation sim, DirectionState d) { return (int)((WidthFx(sim, d) + 500) / 1000); }

        /// <summary>Hexes whose enemy divisions matter for a direction: the target region + everything within 2 hexes of the segment.</summary>
        public static HashSet<int> WatchTiles(Simulation sim, FrontState f, DirectionState dir)
        {
            var set = new HashSet<int>();
            if (dir.TargetRegion >= 0 && dir.TargetRegion < sim.State.Regions.Count) foreach (int t in sim.State.Regions[dir.TargetRegion].Tiles) set.Add(t);
            foreach (int t in dir.Tiles)
            {
                set.Add(t);
                for (int d1 = 0; d1 < TileGraph.MaxDegree; d1++)
                {
                    int n1 = sim.Graph.Neighbor(t, d1); if (n1 < 0) continue;
                    set.Add(n1);
                    for (int d2 = 0; d2 < TileGraph.MaxDegree; d2++) { int n2 = sim.Graph.Neighbor(n1, d2); if (n2 >= 0) set.Add(n2); }
                }
            }
            return set;
        }

        public static Fog.Estimate EnemyEstimate(Simulation sim, FrontState f, DirectionState dir)
        {
            return Fog.EnemiesOn(sim, f.Owner, WatchTiles(sim, f, dir), dir.Id);
        }

        /// <summary>null = this direction may be the main operation; else a localization key with the reason it may not.</summary>
        public static string CanBeMain(Simulation sim, FrontState f, DirectionState dir, bool ignoreOtherMain = false)
        {
            var rules = sim.Db.Rules;
            if (Width(sim, dir) < rules.MainOpMinWidth) return "main_too_narrow";
            if (EnemyEstimate(sim, f, dir).Total < rules.MainOpMinEnemyDivisions) return "main_too_few_enemies";
            if (!ignoreOtherMain) foreach (var o in f.Directions) if (o != dir && o.Main) return "main_already_set";
            return null;
        }

        // ------------------------------------------------------------------ auto directions (AI, and the "auto" button for the player)
        public static void AutoDirections(Simulation sim, FrontState f, int chunk = 8)
        {
            EnsureFresh(sim);
            List<List<int>> segs;
            if (!sim.Cache.Segments.TryGetValue(f.Id, out segs)) return;
            var s = sim.State;
            foreach (var seg in segs)
            {
                for (int i = 0; i < seg.Count; i += chunk)
                {
                    var tiles = seg.GetRange(i, System.Math.Min(chunk, seg.Count - i));
                    bool covered = false;
                    foreach (var d in f.Directions) foreach (int t in tiles) if (d.Tiles.Contains(t)) { covered = true; break; }
                    if (covered) continue;
                    int target = MostCommonEnemyRegion(sim, f, tiles);
                    f.Directions.Add(new DirectionState { Id = s.NextDirectionId++, Name = "", Tiles = tiles, TargetRegion = target, Mode = 0 });
                }
            }
        }

        public static int MostCommonEnemyRegion(Simulation sim, FrontState f, List<int> tiles)
        {
            var count = new Dictionary<int, int>();
            foreach (int t in tiles)
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(t, d);
                    if (nb < 0 || sim.State.Tiles[nb].Controller != f.Enemy) continue;
                    int r = sim.State.Tiles[nb].Region; if (r < 0) continue;
                    int c; count.TryGetValue(r, out c); count[r] = c + 1;
                }
            int best = -1, bc = 0;
            foreach (var kv in count) if (kv.Value > bc || (kv.Value == bc && kv.Key < best)) { best = kv.Key; bc = kv.Value; }
            return best;
        }

        // ------------------------------------------------------------------ distribution of divisions + orders
        struct Slot { public int Est; public FrontState Front; public DirectionState Dir; public long Weight; public int Have; public int MidTile; }

        static void DistributeAndOrder(Simulation sim)
        {
            for (int ci = 0; ci < sim.State.Countries.Count; ci++) DistributeCountry(sim, ci);
            OrderIdle(sim, -1);
        }

        /// <summary>Distributes one country's divisions over its directions and gives the idle ones their orders now (a command that changed the fronts calls this instead of waiting for the next schedule).</summary>
        public static void Rebalance(Simulation sim, int ci)
        {
            DistributeCountry(sim, ci);
            OrderIdle(sim, ci);
        }

        static void DistributeCountry(Simulation sim, int ci)
        {
            var s = sim.State;
            {
                var c = s.Countries[ci];
                if (!c.Alive) return;
                bool cover = c.AutoCover;
                if (cover) AutoCoverPrepare(sim, ci);
                var slots = new List<Slot>();
                foreach (var f in s.Fronts)
                {
                    if (f.Owner != ci) continue;
                    foreach (var d in f.Directions) slots.Add(new Slot { Front = f, Dir = d, Weight = WeightOf(sim, f, d, cover || d.Group != 0), Est = cover ? EnemyEstimate(sim, f, d).Total : 0, MidTile = d.Tiles[d.Tiles.Count / 2] });
                }
                if (slots.Count == 0) return;

                var units = new List<UnitState>();
                foreach (var u in s.Units) if (u.Owner == ci && !(u.Pinned && u.Direction == 0) && !u.Retreating && !(cover && u.TrainingDays > 0)) units.Add(u);   // a retreating division takes no orders   // auto-cover leaves divisions in training alone
                units.Sort((x, y) => x.Id.CompareTo(y.Id));
                if (units.Count == 0) return;

                long total = 0; foreach (var sl in slots) total += sl.Weight;
                // drop stale assignments, count pinned ones, release surplus
                var counts = new Dictionary<int, int>();
                var free = new List<UnitState>();
                foreach (var u in units)
                {
                    int di = -1;
                    for (int i = 0; i < slots.Count; i++) if (slots[i].Dir.Id == u.Direction && GroupOk(slots[i].Front, slots[i].Dir, u)) { di = i; break; }
                    if (di < 0) { u.Direction = 0; free.Add(u); continue; }
                    int have; counts.TryGetValue(u.Direction, out have);
                    long need = units.Count * slots[di].Weight * 1000 / total;
                    if (!u.Pinned && (have + 1) * 1000 > need + 1000) { u.Direction = 0; free.Add(u); continue; } // surplus here
                    counts[u.Direction] = have + 1;
                }
                foreach (var u in free)
                {
                    int best = -1; long bestDeficit = long.MinValue; int bestDist = int.MaxValue;
                    for (int i = 0; i < slots.Count; i++)
                    {
                        if (!GroupOk(slots[i].Front, slots[i].Dir, u)) continue;
                        int have; counts.TryGetValue(slots[i].Dir.Id, out have);
                        long deficit = units.Count * slots[i].Weight * 1000 / total - have * 1000;
                        int dist = sim.Graph.Distance(u.Tile, slots[i].MidTile);
                        bool tieWin = deficit == bestDeficit && (cover && slots[i].Est != (best >= 0 ? slots[best].Est : -1) ? slots[i].Est > (best >= 0 ? slots[best].Est : -1) : dist < bestDist);   // auto-cover: the larger enemy estimate first
                        if (deficit > bestDeficit || tieWin) { best = i; bestDeficit = deficit; bestDist = dist; }
                    }
                    if (best < 0) continue;
                    u.Direction = slots[best].Dir.Id;
                    int h; counts.TryGetValue(u.Direction, out h); counts[u.Direction] = h + 1;
                }
            }
        }

        static void OrderIdle(Simulation sim, int onlyOwner)
        {
            var s = sim.State;
            // orders for idle divisions on a direction
            var plans = new Dictionary<int, Dictionary<int, int>>();   // direction id -> spread plan, made once per pass (derived from the state, never stored)
            foreach (var u in s.Units.ToArray())
            {
                if (onlyOwner >= 0 && u.Owner != onlyOwner) continue;
                if (u.Direction == 0 || u.Path.Count > 0 || u.BattleId != 0 || u.TrainingDays > 0 || u.Retreating) continue;
                FrontState f; var dir = DirectionById(sim, u.Direction, out f);
                if (dir == null) { u.Direction = 0; continue; }
                Order(sim, u, f, dir, plans);
            }
        }

        /// <summary>Auto-cover pre-pass: directions along every front of the country (Hold), and divisions whose manual order is finished become free again.</summary>
        static void AutoCoverPrepare(Simulation sim, int ci)
        {
            foreach (var f in sim.State.Fronts) if (f.Owner == ci) AutoDirections(sim, f);
            foreach (var u in sim.State.Units)
                if (u.Owner == ci && u.Pinned && u.Direction == 0 && u.Path.Count == 0 && u.BattleId == 0 && u.TrainingDays == 0 && !u.Retreating) u.Pinned = false;
        }

        static bool GroupOk(FrontState f, DirectionState d, UnitState u) { int g = d.Group != 0 ? d.Group : f.Group; return g == 0 || u.Group == g; }   // a direction made for an army belongs to that army, else the front's army

        static long WeightOf(Simulation sim, FrontState f, DirectionState d, bool byWidth = false)
        {
            long w = 1000 + 1500L * EnemyEstimate(sim, f, d).Total;
            if (byWidth) w = w * WidthFx(sim, d) / 1000;   // auto-cover: wider directions get more divisions
            long def = 0;
            foreach (int t in d.Tiles) def += sim.Db.Terrains[sim.State.Tiles[t].Terrain].DefenseBonusFx;
            def /= d.Tiles.Count;
            w = w * (1000 - def / 2) / 1000;                 // good defensive terrain needs fewer divisions
            if (d.Main) w = w * 3 / 2;
            return w < 100 ? 100 : w;
        }

        static void Order(Simulation sim, UnitState u, FrontState f, DirectionState dir, Dictionary<int, Dictionary<int, int>> plans)
        {
            var s = sim.State;
            var st = Divisions.StatsOf(sim, u);
            bool healthy = u.Supplied && u.Organization * 2 >= st.MaxOrganization && u.Strength * 2 >= st.MaxStrength;
            bool canAttack = healthy && u.RetreatCooldown == 0;   // right after a retreat: no attack orders (Retreat.cs)
            // divisions of this owner already walking somewhere count as standing at their destination (see "hold" below and the retreat branch)
            var arriving = new Dictionary<int, int>();
            foreach (var o in s.Units)
                if (o.Owner == u.Owner && o.Id != u.Id && o.Path.Count > 0) { int end = o.Path[o.Path.Count - 1]; int n; arriving.TryGetValue(end, out n); arriving[end] = n + 1; }


            if (dir.Mode == 1 && canAttack && dir.TargetRegion >= 0 && sim.AtWar(f.Owner, f.Enemy))   // never an attack order in peace
            {
                var target = s.Regions[dir.TargetRegion];
                int goalTile = target.BigCity ? target.CityTile : -1;
                // Advance.LegalPath: never an order the advance rule would refuse (unconnected or too far ahead of the flanks); null = hold instead
                var path = Advance.LegalPath(sim, u, t =>
                {
                    if (s.Tiles[t].Controller != f.Enemy || s.Tiles[t].Region != dir.TargetRegion) return false;
                    return goalTile < 0 || t == goalTile;
                }, 40);
                if (path != null && path.Count > 0) { u.Path = path; u.MoveProgress = 0; return; }
            }
            if (!healthy && !(u.Supplied && dir.Mode == 0))
            {
                var back = Advance.SafePath(sim, u, t =>
                {
                    if (s.Tiles[t].Controller != u.Owner || !sim.Cache.IsSupplied(u.Owner, t) || sim.Cache.BorderOf[f.Id].Contains(t)) return false;
                    int coming; arriving.TryGetValue(t, out coming);
                    return sim.Cache.UnitsAt(t).Count + coming < sim.StackSoft(t);   // room for one more (balance report P3: all wounded divisions retreated to the same hex)
                }, 14);
                if (back != null && back.Count > 0) { u.Path = back; u.MoveProgress = 0; return; }
            }

            // hold: stand on the best free hex of the segment (fewest friends, best terrain, nearest).
            // Divisions already walking to a hex count as being there: otherwise every idle division of the tick picks the same
            // "free" hex and the surplus waits at its full door for hundreds of days (balance report P3).
            // a direction made for an army (the player picked a stretch) holds only tiles that have supply: a division on an unsupplied border tile loses organization and walks home (ping-pong)
            bool onlySupplied = dir.Group != 0;
            if (onlySupplied)
            {
                // a stretch the player gave to an army: the divisions are spread at equal intervals over its supplied tiles (StretchSupply.SpreadPlan); with no supplied tile nobody walks anywhere
                Dictionary<int, int> plan;
                if (!plans.TryGetValue(dir.Id, out plan)) plans[dir.Id] = plan = StretchSupply.SpreadPlan(sim, dir, u.Owner);
                int target;
                if (!plan.TryGetValue(u.Id, out target) || target == u.Tile) return;
                var way = sim.Paths.FindPath(u.Owner, u.Tile, target, 8000);
                if (way != null) { string legalErr; way = Advance.LegalPrefix(sim, u.Owner, way, out legalErr); }
                if (way != null && way.Count > 0) { u.Path = way; u.MoveProgress = 0; }
                return;
            }
            // Peace-army probe (balance_notes.md, session 19): auto-cover sent divisions to ANY tile of the border line. At the start LAB has supply on 3 of 98 border tiles, so
            // the army walked out of supply and bled organization (-3 per day: 0 % after 35 days) and strength. Hold only on supplied tiles (the same rule as for a stretch
            // given to an army); a division that already stands on a supplied line tile stays, one on an unsupplied line tile moves to a supplied one when there is room.
            bool supplyKnown = StretchSupply.Known(sim) && !s.Countries[f.Owner].IsAI;   // a human holds supplied tiles, in peace and at war (LAB: three of nine divisions were at 0 % organization 20 days into a war). The AI keeps its lines: the same rule for the AI made its wars worse (more stalemates, futile and costly wars, balance_notes.md session 19)
            if (dir.Tiles.Contains(u.Tile) && (!supplyKnown || sim.Cache.IsSupplied(u.Owner, u.Tile))) return;
            int bestTile = -1; long bestScore = long.MaxValue;
            foreach (int t in dir.Tiles)
            {
                if (supplyKnown && !sim.Cache.IsSupplied(u.Owner, t)) continue;
                int friends = 0; foreach (var o in sim.Cache.UnitsAt(t)) if (o.Owner == u.Owner) friends++;
                int coming; arriving.TryGetValue(t, out coming); friends += coming;
                if (friends >= sim.StackSoft(t)) continue;
                long score = friends * 10000L + sim.Graph.Distance(u.Tile, t) * 100L - sim.Db.Terrains[s.Tiles[t].Terrain].DefenseBonusFx / 20;
                if (score < bestScore) { bestScore = score; bestTile = t; }
            }
            if (bestTile < 0) return;
            var p = sim.Paths.FindPath(u.Owner, u.Tile, bestTile, 8000);
            if (p != null) { string advErr; p = Advance.LegalPrefix(sim, u.Owner, p, out advErr); }   // a shortcut over enemy ground the advance rule refuses is cut off
            if (p != null && p.Count > 0) { u.Path = p; u.MoveProgress = 0; }
        }

        // ------------------------------------------------------------------ AI helper: plan modes for every front of a country
        public static void AutoPlan(Simulation sim, CountryState c)
        {
            foreach (var f in sim.State.Fronts)
            {
                if (f.Owner != c.Index) continue;
                AutoDirections(sim, f);
                long own = 0; int ownDivs = 0;
                foreach (var u in sim.State.Units)
                    if (u.Owner == c.Index) { own += Fx.Mul(Divisions.StatsOf(sim, u).Attack, Fx.Div(u.Strength, Divisions.StatsOf(sim, u).MaxStrength)); ownDivs++; }
                DirectionState weakest = null; int weakestEst = int.MaxValue;
                foreach (var d in f.Directions)
                {
                    int est = EnemyEstimate(sim, f, d).Total;
                    // attack where we clearly outnumber the enemy, hold elsewhere
                    d.Mode = (ownDivs > 0 && est * 2 <= ownDivs && own > 0 && sim.AtWar(f.Owner, f.Enemy)) ? 1 : 0;
                    if (est < weakestEst) { weakestEst = est; weakest = d; }
                }
                // the direction with the most enemies that still qualifies becomes the main operation
                foreach (var d in f.Directions) d.Main = false;
                DirectionState main = null; int mainEst = -1;
                foreach (var d in f.Directions)
                {
                    int est = EnemyEstimate(sim, f, d).Total;
                    if (CanBeMain(sim, f, d, true) == null && est > mainEst) { main = d; mainEst = est; }
                }
                if (main != null) main.Main = true;
            }
        }
    }
}
