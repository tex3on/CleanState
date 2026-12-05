using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// A "stretch" of a border: all tiles of one country (by controller) that touch land held by ONE neighbour and form one connected group
    /// (tile next to tile). It ends where the border meets the sea, a different neighbour, or a gap (a tile of the border that does not touch the neighbour).
    /// What the player sees: the whole line along which my land meets that neighbour, without a break.
    /// Pure function of the state (no cache, nothing stored), so the view, the command and the tests all get the same answer.
    /// </summary>
    public sealed class Stretch
    {
        public int Owner, Enemy;
        public List<int> Tiles = new List<int>();   // own tiles, BFS order from the lowest tile index
    }

    public static class BorderStretch
    {
        /// <summary>Error key when `neighbour` cannot be a border partner of `owner`: bad_target (not a living other country) or not_neighbour (no shared border). null = fine.</summary>
        public static string CheckNeighbour(Simulation sim, int owner, int neighbour)
        {
            var s = sim.State;
            if (neighbour < 0 || neighbour >= s.Countries.Count || neighbour == owner || !s.Countries[neighbour].Alive) return "bad_target";
            return Of(sim, owner, neighbour).Count == 0 ? "not_neighbour" : null;
        }

        /// <summary>Every stretch of the country's border, ordered by neighbour index, then by lowest tile.</summary>
        public static List<Stretch> All(Simulation sim, int owner)
        {
            var result = new List<Stretch>();
            var borders = BorderTiles(sim, owner, -1);
            var enemies = new List<int>(borders.Keys); enemies.Sort();
            foreach (int e in enemies) AddComponents(sim, owner, e, borders[e], result);
            return result;
        }

        /// <summary>The stretches of the border with one neighbour.</summary>
        public static List<Stretch> Of(Simulation sim, int owner, int enemy)
        {
            var result = new List<Stretch>();
            var borders = BorderTiles(sim, owner, enemy);
            List<int> l;
            if (borders.TryGetValue(enemy, out l)) AddComponents(sim, owner, enemy, l, result);
            return result;
        }

        /// <summary>The stretch with the neighbour that contains `tile`, or null (the tile is not an own tile touching that neighbour).</summary>
        public static Stretch Containing(Simulation sim, int owner, int enemy, int tile)
        {
            foreach (var st in Of(sim, owner, enemy)) if (st.Tiles.Contains(tile)) return st;
            return null;
        }

        /// <summary>
        /// The part of a stretch between two of its tiles: every tile that lies on a shortest tile-to-tile path inside the stretch, ordered from `from` to `to`.
        /// null when `to` cannot be reached inside the stretch.
        /// </summary>
        public static List<int> Between(Simulation sim, Stretch st, int from, int to)
        {
            var set = new HashSet<int>(st.Tiles);
            if (!set.Contains(from) || !set.Contains(to)) return null;
            var da = Distances(sim, set, from); var db = Distances(sim, set, to);
            int total;
            if (!da.TryGetValue(to, out total)) return null;
            var part = new List<int>();
            foreach (int t in st.Tiles) { int a, b; if (da.TryGetValue(t, out a) && db.TryGetValue(t, out b) && a + b == total) part.Add(t); }
            part.Sort((x, y) => { int c = da[x].CompareTo(da[y]); return c != 0 ? c : x.CompareTo(y); });
            return part;
        }

        internal static Dictionary<int, int> Distances(Simulation sim, HashSet<int> set, int start)
        {
            var dist = new Dictionary<int, int> { { start, 0 } };
            var queue = new List<int> { start };
            for (int i = 0; i < queue.Count; i++)
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(queue[i], d);
                    if (nb >= 0 && set.Contains(nb) && !dist.ContainsKey(nb)) { dist[nb] = dist[queue[i]] + 1; queue.Add(nb); }
                }
            return dist;
        }

        /// <summary>Own tiles (controller) touching land of each other country, ascending tile order. onlyEnemy >= 0 limits the scan to one neighbour.</summary>
        static SortedDictionary<int, List<int>> BorderTiles(Simulation sim, int owner, int onlyEnemy)
        {
            var s = sim.State;
            var result = new SortedDictionary<int, List<int>>();
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                if (s.Tiles[t].Controller != owner) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(t, d);
                    if (nb < 0) continue;
                    int e = s.Tiles[nb].Controller;
                    if (e < 0 || e == owner || (onlyEnemy >= 0 && e != onlyEnemy) || !s.Countries[e].Alive) continue;
                    List<int> l; if (!result.TryGetValue(e, out l)) result[e] = l = new List<int>();
                    if (l.Count == 0 || l[l.Count - 1] != t) l.Add(t);
                }
            }
            return result;
        }

        static void AddComponents(Simulation sim, int owner, int enemy, List<int> border, List<Stretch> into)
        {
            var set = new HashSet<int>(border);
            foreach (var comp in FrontSystem.Components(sim, border, set)) into.Add(new Stretch { Owner = owner, Enemy = enemy, Tiles = comp });
        }
    }

    /// <summary>
    /// HoI4-style front creation: the player points at a stretch of a border and gives it to an army. Makes (or reuses) the standing front against that neighbour,
    /// makes ONE direction for the stretch (all of it, or the part between Tile and EndTile) on Hold, gives it to the army, and the army's divisions spread along it at once.
    /// Errors: bad_target (not a living other country), not_neighbour (no shared border), bad_tile, not_border (the tile is not an own tile touching that neighbour:
    /// an own-only border, the coast, the interior), not_same_stretch (EndTile lies on another stretch), unknown_army, army_empty.
    /// </summary>
    public sealed class CreateFrontOnStretchCommand : CommandBase
    {
        public int Neighbour;
        public int Group;         // the army (army group) that gets the stretch
        public int Tile;          // any own tile of the stretch
        public int EndTile = -1;  // -1 = the whole stretch; else only the part between Tile and EndTile

        public override string Validate(Simulation sim)
        {
            var s = sim.State;
            string err = BorderStretch.CheckNeighbour(sim, CountryIndex, Neighbour);
            if (err != null) return err;
            if (Tile < 0 || Tile >= s.Tiles.Length || (EndTile != -1 && (EndTile < 0 || EndTile >= s.Tiles.Length))) return "bad_tile";
            var st = BorderStretch.Containing(sim, CountryIndex, Neighbour, Tile);
            if (st == null) return "not_border";
            if (EndTile >= 0 && BorderStretch.Between(sim, st, Tile, EndTile) == null)
            {
                foreach (var o in BorderStretch.Of(sim, CountryIndex, Neighbour)) if (o.Tiles.Contains(EndTile)) return "not_same_stretch";
                return "not_border";
            }
            if (DeleteGroupCommand.FindGroup(C(sim), Group) == null) return "unknown_army";
            bool any = false; foreach (var u in s.Units) if (u.Owner == CountryIndex && u.Group == Group) { any = true; break; }
            return any ? null : "army_empty";
        }

        public override void Execute(Simulation sim)
        {
            var s = sim.State;
            var st = BorderStretch.Containing(sim, CountryIndex, Neighbour, Tile);
            var tiles = EndTile >= 0 ? BorderStretch.Between(sim, st, Tile, EndTile) : new List<int>(st.Tiles);

            var f = FrontSystem.FindFront(sim, CountryIndex, Neighbour);
            if (f == null) { f = new FrontState { Id = s.NextFrontId++, Owner = CountryIndex, Enemy = Neighbour }; s.Fronts.Add(f); }
            f.Standing = true;   // the player made it: it stays after a war, and becomes the war front when war starts
            sim.Cache.FrontsDirty = true;
            FrontSystem.EnsureFresh(sim);

            var g = DeleteGroupCommand.FindGroup(C(sim), Group);
            // a tile belongs to one direction only: the new one takes over
            var taken = new HashSet<int>(tiles);
            foreach (var d in f.Directions) d.Tiles.RemoveAll(t => taken.Contains(t));
            for (int i = f.Directions.Count - 1; i >= 0; i--)
                if (f.Directions[i].Tiles.Count == 0) { foreach (var u in s.Units) if (u.Direction == f.Directions[i].Id) u.Direction = 0; f.Directions.RemoveAt(i); }
            var dir = new DirectionState
            {
                Id = s.NextDirectionId++, Name = g != null ? g.Name : "", Tiles = new List<int>(tiles),
                TargetRegion = FrontSystem.MostCommonEnemyRegion(sim, f, tiles), Mode = 0, Group = Group
            };
            f.Directions.Add(dir);

            // the army takes the stretch over: its manual orders are over, the usual distribution (stack limit, supply, Hold) does the rest
            foreach (var u in s.Units) if (u.Owner == CountryIndex && u.Group == Group && u.TrainingDays == 0 && !u.Retreating) { u.Pinned = false; u.Direction = 0; }
            FrontSystem.Rebalance(sim, CountryIndex);
        }
    }
}
