using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Scars (week 2 batch, item 8): permanent marks a cycle leaves on tiles, kept across every reset, at most Rules.ScarMaxPerRegion per region.
    ///  - Battlefield: a tile where at least ScarBattleKills divisions were destroyed or ScarBattleCombatDays division-days of combat took place.
    ///    Any division defending there gets +ScarBattleDefence (old trenches); a holder of the Old Trenches card gets LegacyTrenchesDefence more.
    ///  - Old frontier: a tile that was a front line for at least ScarFrontierDays. At every reset each country gets a ready supply hub on its best
    ///    old-frontier tile (ScarFrontierHubsPerCountry, the per-region hub limit respected).
    /// Made once per cycle end (Make): per region, the best new battlefield tile, then the best new frontier tile, while the region has room.
    /// </summary>
    public static class Scars
    {
        public const string Battlefield = "battlefield", Frontier = "frontier";

        /// <summary>Creates the scars of the cycle that just ended from its counters. Returns (battlefield, frontier) counts made.</summary>
        public static void Make(Simulation sim, out int battle, out int frontier)
        {
            var s = sim.State; var r = sim.Db.Rules; var run = s.Cycle;
            battle = frontier = 0;
            if (run == null || run.TileKills == null) return;
            int nr = s.Regions.Count;
            var count = new int[nr];
            var has = new HashSet<long>();
            foreach (var sc in s.Scars)
            {
                int rg = s.Tiles[sc.Tile].Region;
                if (rg >= 0) count[rg]++;
                has.Add(Key(sc.Tile, sc.Type));
            }
            var bestBattle = new int[nr]; var bestBattleW = new int[nr]; var bestFront = new int[nr]; var bestFrontW = new int[nr];
            for (int i = 0; i < nr; i++) { bestBattle[i] = bestFront[i] = -1; }
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                int rg = s.Tiles[t].Region; if (rg < 0) continue;
                int kills = run.TileKills[t], combat = run.TileCombat[t], front = run.TileFront[t];
                if ((kills >= r.ScarBattleKills || combat >= r.ScarBattleCombatDays) && !has.Contains(Key(t, Battlefield)))
                {
                    int w = kills * 10 + combat;
                    if (w > bestBattleW[rg]) { bestBattleW[rg] = w; bestBattle[rg] = t; }   // ties: the lower tile (it came first)
                }
                if (front >= r.ScarFrontierDays && !has.Contains(Key(t, Frontier)))
                {
                    if (front > bestFrontW[rg]) { bestFrontW[rg] = front; bestFront[rg] = t; }
                }
            }
            for (int rg = 0; rg < nr; rg++)
            {
                if (bestBattle[rg] >= 0 && count[rg] < r.ScarMaxPerRegion) { s.Scars.Add(new ScarState { Tile = bestBattle[rg], Type = Battlefield, Cycle = s.CycleNumber, Weight = bestBattleW[rg] }); count[rg]++; battle++; }
                if (bestFront[rg] >= 0 && count[rg] < r.ScarMaxPerRegion) { s.Scars.Add(new ScarState { Tile = bestFront[rg], Type = Frontier, Cycle = s.CycleNumber, Weight = bestFrontW[rg] }); count[rg]++; frontier++; }
            }
            s.Scars.Sort((a, b) => a.Tile != b.Tile ? a.Tile.CompareTo(b.Tile) : string.CompareOrdinal(a.Type, b.Type));
            sim.Cache.ScarVersion = -1;
        }

        static long Key(int tile, string type) { return (long)tile * 4 + (type == Battlefield ? 1 : 2); }

        /// <summary>True when a battlefield scar lies on the tile (lookup table rebuilt from State.Scars when it changed).</summary>
        public static bool IsBattlefield(Simulation sim, int tile)
        {
            var cache = sim.Cache;
            if (cache.ScarVersion != sim.State.Scars.Count)
            {
                cache.BattleScarTiles.Clear();
                foreach (var sc in sim.State.Scars) if (sc.Type == Battlefield) cache.BattleScarTiles.Add(sc.Tile);
                cache.ScarVersion = sim.State.Scars.Count;
            }
            return cache.BattleScarTiles.Count > 0 && cache.BattleScarTiles.Contains(tile);
        }

        /// <summary>Extra defence (Fx fraction) of a division of `owner` defending on `tile`: the battlefield scar, plus the Old Trenches card.</summary>
        public static long DefenceBonus(Simulation sim, int owner, int tile)
        {
            if (sim.State.Scars.Count == 0 || !IsBattlefield(sim, tile)) return 0;
            var r = sim.Db.Rules; long v = Fx.FromDouble(r.ScarBattleDefence);
            if (Legacy.Has(sim.Country(owner), Legacy.OldTrenches)) v += Fx.FromDouble(r.LegacyTrenchesDefence);
            return v;
        }

        /// <summary>At a reset: every living country gets ScarFrontierHubsPerCountry ready hubs on its best old-frontier tiles (highest front days, then lowest tile).</summary>
        public static void FrontierHubs(Simulation sim)
        {
            var s = sim.State; int per = sim.Db.Rules.ScarFrontierHubsPerCountry;
            if (per <= 0 || s.Scars.Count == 0) return;
            foreach (var c in s.Countries)
            {
                if (!c.Alive) continue;
                var cands = new List<ScarState>();
                foreach (var sc in s.Scars) if (sc.Type == Frontier && s.Tiles[sc.Tile].Owner == c.Index) cands.Add(sc);
                cands.Sort((a, b) => a.Weight != b.Weight ? b.Weight.CompareTo(a.Weight) : a.Tile.CompareTo(b.Tile));
                int placed = 0;
                foreach (var sc in cands) { if (placed >= per) break; if (PlaceHub(sim, c.Index, sc.Tile)) placed++; }
            }
        }

        /// <summary>A finished supply hub of `country` on `tile` when the rules allow it (own land tile it controls, no hub there, the region below its limit). False = not placed.</summary>
        public static bool PlaceHub(Simulation sim, int country, int tile)
        {
            var s = sim.State;
            if (!CanHold(sim, country, tile)) return false;
            var sp = new SupplyPointState { Id = s.NextSupplyPointId++, Tile = tile, Owner = country, DaysLeft = 0 };
            s.SupplyPoints.Add(sp);
            sim.Cache.AddSupplyPoint(sp);
            sim.Cache.InvalidateNetwork();
            return true;
        }

        static bool CanHold(Simulation sim, int country, int tile)
        {
            var s = sim.State;
            if (tile < 0 || tile >= s.Tiles.Length) return false;
            var t = s.Tiles[tile];
            if (t.Owner != country || t.Controller != country || sim.Db.Terrains[t.Terrain].IsWater || !sim.Db.Terrains[t.Terrain].Passable) return false;
            if (sim.Cache.SupplyPointAt(tile) != null) return false;
            int inRegion = 0;
            foreach (var sp in s.SupplyPoints) if (s.Tiles[sp.Tile].Region == t.Region) inRegion++;
            return t.Region < 0 || inRegion < sim.Db.Rules.SupplyPointMaxPerRegion;
        }

        /// <summary>The own tile farthest (in steps) from the country's hubs and capital city that may hold a hub; ties: lowest tile. -1 = none.</summary>
        public static int FarthestFromHubs(Simulation sim, int country)
        {
            var s = sim.State; int n = s.Tiles.Length;
            var dist = new int[n]; for (int i = 0; i < n; i++) dist[i] = -1;
            var q = new List<int>();
            foreach (var sp in s.SupplyPoints) if (sp.Owner == country && dist[sp.Tile] < 0) { dist[sp.Tile] = 0; q.Add(sp.Tile); }
            var c = s.Countries[country];
            if (c.CapitalRegion >= 0) { int city = s.Regions[c.CapitalRegion].CityTile; if (city >= 0 && dist[city] < 0) { dist[city] = 0; q.Add(city); } }
            for (int h = 0; h < q.Count; h++)
            {
                int t = q[h];
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(t, d);
                    if (nb < 0 || dist[nb] >= 0 || s.Tiles[nb].Owner != country) continue;
                    dist[nb] = dist[t] + 1; q.Add(nb);
                }
            }
            int best = -1;
            for (int t = 0; t < n; t++) if (dist[t] > 0 && (best < 0 || dist[t] > dist[best]) && CanHold(sim, country, t)) best = t;
            return best;
        }
    }
}
