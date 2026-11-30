using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Enclave rule (front quality). A connected group of tiles held by one country, at most enclaveMaxTiles big, completely surrounded by ONE country it is at war
    /// with and not connected to its own supply network ("out of supply"), collapses after enclaveCollapseDays in a row: its tiles flip to the surrounding side.
    /// Divisions of the loser standing on them break out to the nearest connected own tile when a clear route of at most enclaveRetreatSteps steps exists;
    /// otherwise they lose organization and strength every day and are destroyed after enclaveSurrenderDays.
    /// Not touched: groups with a big city's city hex (sieges decide those, encirclement of cities is a separate feature), groups with a supply source (they are
    /// the network), peacetime exclaves (needs a war). Supply points on flipped tiles follow the existing capture rule (destroyed); city tiles of ordinary
    /// regions flip like any captured tile.
    /// State: GameState.EnclaveTimers (days per tile) and UnitState.CutOffDays. Runs after combat and siege, before diplomacy.
    /// </summary>
    public sealed class EnclaveSystem : ISimSystem
    {
        readonly List<int> comp = new List<int>();
        int[] flood; int floodStamp;
        int[] seen; int seenStamp;

        public void Tick(Simulation sim)
        {
            var s = sim.State; var rules = sim.Db.Rules; int n = s.Tiles.Length;
            var justFlipped = new HashSet<int>();
            if (s.Wars.Count > 0 || s.EnclaveTimers.Count > 0) Scan(sim, justFlipped);
            // cut-off divisions: relieved, break out, or starve (the ones that were cut off today were already handled)
            foreach (var u in s.Units.ToArray())
                if (u.CutOffDays > 0 && !justFlipped.Contains(u.Id)) CutOffDay(sim, u, false);
        }

        void Scan(Simulation sim, HashSet<int> justFlipped)
        {
            var s = sim.State; var rules = sim.Db.Rules; var g = sim.Graph; int n = s.Tiles.Length;
            if (flood == null || flood.Length != n) { flood = new int[n]; seen = new int[n]; floodStamp = seenStamp = 0; }
            var prev = new Dictionary<int, int>();
            foreach (var t in s.EnclaveTimers) prev[t.Tile] = t.Days;
            var next = new List<EnclaveTimer>();
            var collapsing = new List<List<int>>(); var collapsingBy = new List<int>(); var collapsingFrom = new List<int>();
            seenStamp++;

            for (int t = 0; t < n; t++)
            {
                int c = s.Tiles[t].Controller;
                if (c < 0 || seen[t] == seenStamp || !s.Countries[c].Alive || !sim.IsAtAnyWar(c) || sim.Cache.InNetwork(c, t)) continue;

                // flood the group (tiles of the same controller, none of them in the network, so the group has no supply source)
                floodStamp++; comp.Clear(); comp.Add(t); flood[t] = floodStamp; bool big = false;
                for (int i = 0; i < comp.Count && !big; i++)
                    for (int d = 0; d < TileGraph.MaxDegree; d++)
                    {
                        int nb = g.Neighbor(comp[i], d);
                        if (nb < 0 || flood[nb] == floodStamp || s.Tiles[nb].Controller != c) continue;
                        flood[nb] = floodStamp; comp.Add(nb);
                        if (comp.Count > rules.EnclaveMaxTiles) { big = true; break; }
                    }
                foreach (int x in comp) seen[x] = seenStamp;
                if (big) continue;

                // fully surrounded by one country at war with the holder (impassable neighbours do not count); no big-city hex inside
                int enemy = -2; bool ok = true;
                foreach (int x in comp)
                {
                    int ri = s.Tiles[x].Region;
                    if (ri >= 0 && s.Regions[ri].BigCity && s.Regions[ri].CityTile == x) { ok = false; break; }
                    for (int d = 0; d < TileGraph.MaxDegree; d++)
                    {
                        int nb = g.Neighbor(x, d);
                        if (nb < 0 || flood[nb] == floodStamp) continue;
                        var terrain = sim.Db.Terrains[s.Tiles[nb].Terrain];
                        if (!terrain.Passable || terrain.IsWater) continue;
                        int o = s.Tiles[nb].Controller;
                        if (enemy == -2) enemy = o; else if (enemy != o) { ok = false; break; }
                    }
                    if (!ok) break;
                }
                if (!ok || enemy < 0 || enemy == c || !sim.AtWar(c, enemy)) continue;

                int min = int.MaxValue;
                var tiles = new List<int>(comp); tiles.Sort();
                var days = new List<int>();
                foreach (int x in tiles) { int p; prev.TryGetValue(x, out p); days.Add(p + 1); if (p + 1 < min) min = p + 1; }
                if (min >= rules.EnclaveCollapseDays) { collapsing.Add(tiles); collapsingBy.Add(enemy); collapsingFrom.Add(c); continue; }
                for (int i = 0; i < tiles.Count; i++) next.Add(new EnclaveTimer { Tile = tiles[i], Days = days[i] });
            }
            next.Sort((a, b) => a.Tile.CompareTo(b.Tile));
            s.EnclaveTimers = next;

            for (int k = 0; k < collapsing.Count; k++)
            {
                int by = collapsingBy[k], from = collapsingFrom[k];
                var set = new HashSet<int>(collapsing[k]);
                foreach (int x in collapsing[k]) sim.SetController(x, by);
                sim.Emit(SimEventType.Message, by, collapsing[k][0], "enclave:" + from);
                // divisions of the loser (and its allies) standing there are now on enemy ground
                foreach (var u in s.Units.ToArray())
                {
                    if (!set.Contains(u.Tile) || !sim.AtWar(u.Owner, by)) continue;
                    u.CutOffDays = 1; justFlipped.Add(u.Id);
                    CutOffDay(sim, u, true);
                }
            }
        }

        /// <summary>One day of a cut-off division: relieved (the tile is ours again), breaks out, or starves.</summary>
        static void CutOffDay(Simulation sim, UnitState u, bool firstDay)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            int ctrl = s.Tiles[u.Tile].Controller;
            if (ctrl < 0 || ctrl == u.Owner || sim.Allied(ctrl, u.Owner) || !sim.AtWar(u.Owner, ctrl)) { u.CutOffDays = 0; return; }
            int to = BreakoutTile(sim, u);
            if (to >= 0)
            {
                if (u.BattleId != 0) { foreach (var b in s.Battles) if (b.Id == u.BattleId) b.Attackers.Remove(u.Id); u.BattleId = 0; }
                u.Path.Clear(); u.MoveProgress = 0; u.CutOffDays = 0;
                sim.Cache.MoveUnit(u, to);
                sim.Emit(SimEventType.UnitMoved, u.Owner, u.Id, "retreat");
                return;
            }
            if (!firstDay) u.CutOffDays++;
            u.Organization -= Fx.FromDouble(rules.EnclaveOrgLossPerDay); if (u.Organization < 0) u.Organization = 0;
            u.Strength -= Fx.FromDouble(rules.EnclaveStrengthLossPerDay);
            if (u.Strength <= 0 || u.CutOffDays > rules.EnclaveSurrenderDays) sim.LoseUnit(u, -1);
        }

        /// <summary>
        /// Nearest tile (breadth first, at most enclaveRetreatSteps steps, no enemy division on the way or on the tile) that the division's side controls and that
        /// is connected to its supply network, or -1. The retreat is an instant move like CombatSystem.Retreat.
        /// </summary>
        static int BreakoutTile(Simulation sim, UnitState u)
        {
            var s = sim.State; var g = sim.Graph; var cache = sim.Cache;
            int steps = sim.Db.Rules.EnclaveRetreatSteps;
            if (steps <= 0) return -1;
            int stamp = cache.BeginScratch();
            var q = cache.ScratchQueue; var depth = cache.ScratchDepth;
            q.Clear(); depth.Clear();
            q.Add(u.Tile); depth.Add(0); cache.Mark(u.Tile, stamp);
            for (int i = 0; i < q.Count; i++)
            {
                int cur = q[i], dcur = depth[i];
                if (dcur >= steps) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = g.Neighbor(cur, d);
                    if (nb < 0 || !cache.Mark(nb, stamp) || !sim.CanEnter(u.Owner, nb) || MovementSystem.HasEnemies(sim, u.Owner, nb)) continue;
                    int ctrl = s.Tiles[nb].Controller;
                    bool mine = ctrl == u.Owner || (ctrl >= 0 && sim.Allied(ctrl, u.Owner));
                    if (mine && cache.InNetwork(u.Owner, nb))
                    {
                        int friendly = 0;
                        foreach (var o in cache.UnitsAt(nb)) if (o.Owner == u.Owner || sim.Allied(o.Owner, u.Owner)) friendly++;
                        if (friendly < sim.StackHard(nb)) return nb;
                    }
                    q.Add(nb); depth.Add(dcur + 1);
                }
            }
            return -1;
        }
    }
}
