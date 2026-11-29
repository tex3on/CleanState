using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Contiguous advance rules (front quality). Before them a division captured every enemy tile it walked into, wherever it came from:
    /// a long order made a one-tile-wide corridor, the enemy cut the neck, and the tail became a "hole" with an isolated division in it.
    ///
    /// Supply network of a country = tiles reachable from its supply sources (capital city tile, finished supply points on tiles it controls)
    /// through tiles controlled by the country or an ally. Depth ("penetration") of a network tile = steps inside the network from the nearest tile
    /// that is not enemy-owned land (own land = 0, a captured enemy tile next to it = 1, ...).
    ///
    /// An enemy tile may be CAPTURED (entered with a controller change; entering without a change, e.g. oblast of a held big city, is untouched) only if
    ///   1. one of its neighbours is in the network of the capturing country (adjacent AND connected), and
    ///   2. it is at most frontMaxSalientDepth deeper than the least advanced front tile within frontFlankRadius steps (a front tile = a network tile
    ///      that touches a capturable enemy tile). A spearhead may be 2 tiles ahead of its flanks, not more; the flanks have to catch up first.
    /// Liberating own or allied land (owner = us or an ally) is only subject to rule 1.
    /// Everything is derived from the state (SimCache rebuilds it lazily), nothing here is saved.
    /// </summary>
    public static class Advance
    {
        // ------------------------------------------------------------------ the network (called by SimCache)
        public static void BuildNetwork(Simulation sim, int country, short[] pen, short[] front)
        {
            var s = sim.State; var g = sim.Graph;
            int n = s.Tiles.Length, nc = s.Countries.Count, off = country * n;
            for (int t = 0; t < n; t++) { pen[off + t] = -1; front[off + t] = -1; }
            var c = s.Countries[country];
            if (!c.Alive) return;
            var allied = new bool[nc];
            for (int o = 0; o < nc; o++) allied[o] = o != country && sim.Allied(country, o);

            var members = new List<int>();
            if (c.CapitalRegion >= 0)
            {
                int ct = s.Regions[c.CapitalRegion].CityTile;
                if (ct >= 0 && s.Tiles[ct].Controller == country) { pen[off + ct] = 0; members.Add(ct); }
            }
            foreach (var sp in s.SupplyPoints)
                if (sp.Owner == country && sp.DaysLeft <= 0 && s.Tiles[sp.Tile].Controller == country && pen[off + sp.Tile] < 0) { pen[off + sp.Tile] = 0; members.Add(sp.Tile); }
            // A country with no supply source at all (capital lost, no finished point) cannot judge connectivity: its largest connected group of tiles (ties: the one
            // with the lowest tile index) counts as the network, so it can still fight back and small cut-off groups still collapse.
            if (members.Count == 0) members = LargestGroup(sim, country, allied);
            foreach (int t in members) pen[off + t] = 0;
            for (int i = 0; i < members.Count; i++)
            {
                int cur = members[i];
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = g.Neighbor(cur, d);
                    if (nb < 0 || pen[off + nb] >= 0) continue;
                    int o = s.Tiles[nb].Controller;
                    if (o != country && !(o >= 0 && allied[o])) continue;
                    pen[off + nb] = 0; members.Add(nb);
                }
            }

            // depth: multi-source BFS inside the network from every member that is not enemy-owned land
            var queue = new List<int>();
            foreach (int t in members)
            {
                int owner = s.Tiles[t].Owner;
                bool enemyOwned = owner >= 0 && owner != country && !allied[owner] && sim.Cache.AtWarFast(country, owner);
                if (enemyOwned) pen[off + t] = short.MaxValue; else queue.Add(t);
            }
            for (int i = 0; i < queue.Count; i++)
            {
                int cur = queue[i];
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = g.Neighbor(cur, d);
                    if (nb < 0 || pen[off + nb] != short.MaxValue) continue;
                    pen[off + nb] = (short)(pen[off + cur] + 1); queue.Add(nb);
                }
            }
            foreach (int t in members) if (pen[off + t] == short.MaxValue) pen[off + t] = 0;   // enemy-owned but cut off from any own land (allied chain): no depth

            // front tiles: network tiles that touch an enemy tile this country could capture
            foreach (int t in members)
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = g.Neighbor(t, d);
                    if (nb >= 0 && IsHostileCapture(sim, country, nb)) { front[off + t] = pen[off + t]; break; }
                }
        }

        static List<int> LargestGroup(Simulation sim, int country, bool[] allied)
        {
            var s = sim.State; var g = sim.Graph; int n = s.Tiles.Length;
            var seen = new bool[n]; List<int> best = new List<int>();
            for (int t = 0; t < n; t++)
            {
                int c0 = s.Tiles[t].Controller;
                if (seen[t] || !(c0 == country || (c0 >= 0 && allied[c0]))) continue;
                var comp = new List<int> { t }; seen[t] = true;
                for (int i = 0; i < comp.Count; i++)
                    for (int d = 0; d < TileGraph.MaxDegree; d++)
                    {
                        int nb = g.Neighbor(comp[i], d);
                        if (nb < 0 || seen[nb]) continue;
                        int o = s.Tiles[nb].Controller;
                        if (o == country || (o >= 0 && allied[o])) { seen[nb] = true; comp.Add(nb); }
                    }
                if (comp.Count > best.Count) best = comp;
            }
            return best;
        }

        // ------------------------------------------------------------------ the rules
        /// <summary>True when walking into `tile` would change its controller away from a country at war with `country`.</summary>
        public static bool IsHostileCapture(Simulation sim, int country, int tile)
        {
            int ctrl = sim.State.Tiles[tile].Controller;
            if (ctrl < 0 || ctrl == country || !sim.Cache.AtWarFast(country, ctrl)) return false;
            return Logistics.OccupyResult(sim, country, tile) >= 0;
        }

        /// <summary>null = the division of `country` may capture `tile` now; else "advance_not_adjacent" / "advance_not_connected" / "advance_too_deep". Always null for tiles that are not hostile captures.</summary>
        public static string CanCapture(Simulation sim, int country, int tile)
        {
            int p; return Evaluate(sim, country, tile, null, out p);
        }

        static int PenOf(Simulation sim, int country, int tile, Dictionary<int, int> virt)
        {
            int v;
            if (virt != null && virt.TryGetValue(tile, out v)) return v;
            return sim.Cache.NetPen(country, tile);
        }

        /// <summary>`virt` = tiles an order has "virtually" captured earlier on its path (tile -> depth), so a whole path can be judged step by step.</summary>
        static string Evaluate(Simulation sim, int country, int tile, Dictionary<int, int> virt, out int newPen)
        {
            newPen = 0;
            if (!IsHostileCapture(sim, country, tile)) return null;
            var s = sim.State; var g = sim.Graph; var rules = sim.Db.Rules;
            int best = int.MaxValue; bool cutOffOwn = false;
            for (int d = 0; d < TileGraph.MaxDegree; d++)
            {
                int nb = g.Neighbor(tile, d);
                if (nb < 0) continue;
                int p = PenOf(sim, country, nb, virt);
                if (p >= 0) { if (p < best) best = p; }
                else { int o = s.Tiles[nb].Controller; if (o == country || (o >= 0 && sim.Allied(country, o))) cutOffOwn = true; }
            }
            if (best == int.MaxValue) return cutOffOwn ? "advance_not_connected" : "advance_not_adjacent";

            int owner = s.Tiles[tile].Owner;
            bool enemyOwned = owner >= 0 && owner != country && !sim.Allied(country, owner) && sim.Cache.AtWarFast(country, owner);
            if (!enemyOwned) { newPen = 0; return null; }   // liberation of own / allied land
            newPen = best + 1;
            int floor = FlankFloor(sim, country, tile, virt);
            if (floor != int.MaxValue && newPen - floor > rules.FrontMaxSalientDepth) return "advance_too_deep";
            return null;
        }

        /// <summary>Smallest depth among the front tiles within frontFlankRadius steps of `tile` (int.MaxValue when there are none).</summary>
        static int FlankFloor(Simulation sim, int country, int tile, Dictionary<int, int> virt)
        {
            var cache = sim.Cache; var g = sim.Graph;
            int radius = sim.Db.Rules.FrontFlankRadius, best = int.MaxValue;
            int stamp = cache.BeginScratch();
            var q = cache.ScratchQueue; var depth = cache.ScratchDepth;
            q.Clear(); depth.Clear();
            q.Add(tile); depth.Add(0); cache.Mark(tile, stamp);
            for (int i = 0; i < q.Count; i++)
            {
                int cur = q[i], dcur = depth[i];
                if (i > 0)
                {
                    int v;
                    int fp = virt != null && virt.TryGetValue(cur, out v) ? v : cache.FrontPen(country, cur);
                    if (fp >= 0 && fp < best) best = fp;
                }
                if (dcur >= radius) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = g.Neighbor(cur, d);
                    if (nb < 0 || !cache.Mark(nb, stamp)) continue;
                    q.Add(nb); depth.Add(dcur + 1);
                }
            }
            return best;
        }

        /// <summary>
        /// The part of `path` (tiles after the start) that may be walked: each hostile capture is judged as if the earlier ones had happened.
        /// `error` = why the first refused step was refused (null when the whole path is fine).
        /// </summary>
        public static List<int> LegalPrefix(Simulation sim, int country, List<int> path, out string error)
        {
            error = null;
            Dictionary<int, int> virt = null;
            for (int i = 0; i < path.Count; i++)
            {
                if (!IsHostileCapture(sim, country, path[i])) continue;
                if (virt == null) virt = new Dictionary<int, int>();
                int pen;
                string err = Evaluate(sim, country, path[i], virt, out pen);
                if (err != null) { error = err; return path.GetRange(0, i); }
                virt[path[i]] = pen;
            }
            return path;
        }

        /// <summary>
        /// Order helper for the AI / FrontSystem: a path to the nearest tile matching `match` that never breaks the advance rule.
        /// First the plain nearest path cut to its legal part (the division walks up to the front line); if nothing is left of it, the nearest matching tile
        /// that can be captured right now, reached over tiles that are not captured on the way. null = nothing to do (hold).
        /// </summary>
        public static List<int> LegalPath(Simulation sim, UnitState u, System.Func<int, bool> match, int maxSteps)
        {
            var plain = sim.Paths.FindNearest(u.Owner, u.Tile, match, maxSteps);
            if (plain != null)
            {
                string err; var legal = LegalPrefix(sim, u.Owner, plain, out err);
                if (legal.Count > 0) return legal;
            }
            return sim.Paths.FindNearestWhere(u.Owner, u.Tile, t => match(t) && CanCapture(sim, u.Owner, t) == null, maxSteps, t => !IsHostileCapture(sim, u.Owner, t));
        }

        /// <summary>Nearest tile matching `match`, walking only over tiles that are not captured on the way (retreats, recovery).</summary>
        public static List<int> SafePath(Simulation sim, UnitState u, System.Func<int, bool> match, int maxSteps)
        {
            return sim.Paths.FindNearestWhere(u.Owner, u.Tile, match, maxSteps, t => !IsHostileCapture(sim, u.Owner, t));
        }
    }
}
