using System;
using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Builds MapData. Two roads:
    /// 1) Generate(): placeholder world (noise continents + Voronoi regions) until your own map is imported.
    /// 2) SplitIntoRegions(): used by the PNG importer — splits each country's hexes into regions of ~N hexes.
    /// Deterministic: same seed = same world.
    /// </summary>
    public static class MapBuilder
    {
        public sealed class Result
        {
            public MapData Map;
            public List<RegionSetup> Regions = new List<RegionSetup>();
        }

        public static Result Generate(Database db, ScenarioDef scenario)
        {
            var g = scenario.Generator;
            var rng = new DeterministicRandom(scenario.Seed);
            var grid = new HexGrid(g.Width, g.Height);
            var map = new MapData { Width = g.Width, Height = g.Height };
            foreach (var t in db.Terrains) map.TerrainPalette.Add(t.Id);
            foreach (var r in db.Resources) map.ResourcePalette.Add(r.Id);
            map.Terrain = new int[grid.Count]; map.Region = new int[grid.Count]; map.Resource = new int[grid.Count];

            int water = FindTerrain(db, true, null), plains = FindTerrain(db, false, "plains");
            var noise = new ValueNoise(rng.NextULong());
            var moisture = new ValueNoise(rng.NextULong());

            // 1. land mask: noise minus distance to the edge, threshold chosen so LandRatio of hexes are land
            var height = new double[grid.Count];
            for (int i = 0; i < grid.Count; i++)
            {
                double x = grid.Col(i) + ((grid.Row(i) & 1) * 0.5), y = grid.Row(i) * 0.866;
                double nx = x / g.Width - 0.5, ny = y / (g.Height * 0.866) - 0.5;
                double edge = Math.Sqrt(nx * nx + ny * ny) * 1.6;
                height[i] = noise.Fractal(x * g.NoiseScale, y * g.NoiseScale, 4) - edge;
            }
            var sorted = (double[])height.Clone();
            Array.Sort(sorted);
            double seaLevel = sorted[(int)((1.0 - g.LandRatio) * (sorted.Length - 1))];

            // 2. terrain from height + moisture, weighted by TerrainDef.GenWeight
            for (int i = 0; i < grid.Count; i++)
            {
                if (height[i] < seaLevel) { map.Terrain[i] = water; continue; }
                double x = grid.Col(i), y = grid.Row(i);
                double h = (height[i] - seaLevel) / (sorted[sorted.Length - 1] - seaLevel + 1e-9);
                double m = moisture.Fractal(x * 0.08, y * 0.08, 3);
                map.Terrain[i] = PickLandTerrain(db, h, m, plains);
            }

            // 3. resources
            for (int i = 0; i < grid.Count; i++)
            {
                map.Resource[i] = -1;
                var terrain = db.Terrains[map.Terrain[i]];
                if (terrain.IsWater) continue;
                foreach (var r in db.Resources)
                    if (r.GenTerrains.Contains(terrain.Id) && rng.Chance(Fx.FromDouble(r.GenChance))) { map.Resource[i] = r.Index; break; }
            }

            // 4. regions: Voronoi-grow from seeds spaced by RegionSize over land
            var land = new List<int>();
            for (int i = 0; i < grid.Count; i++) { map.Region[i] = -1; if (!db.Terrains[map.Terrain[i]].IsWater) land.Add(i); }
            var result = new Result { Map = map };
            SplitIntoRegions(grid, land, g.RegionSize, rng, map.Region, result.Regions, "region");

            // 5. countries: pick capitals far apart, then grow over the region adjacency graph
            AssignCountries(grid, map, result.Regions, scenario.Countries, rng);
            return result;
        }

        /// <summary>
        /// Splits `tiles` (one country or one landmass) into regions of about `size` hexes.
        /// Writes region indexes into regionOfTile and appends RegionSetup entries (city = region seed).
        /// </summary>
        public static void SplitIntoRegions(HexGrid grid, List<int> tiles, int size, DeterministicRandom rng, int[] regionOfTile, List<RegionSetup> regions, string idPrefix)
        {
            if (tiles.Count == 0) return;
            var inSet = new HashSet<int>(tiles);
            int count = Math.Max(1, tiles.Count / Math.Max(1, size));
            var seeds = new List<int>();
            // farthest-point-ish sampling: random candidates, keep the one farthest from existing seeds
            for (int k = 0; k < count; k++)
            {
                int best = -1, bestDist = -1;
                for (int tries = 0; tries < 12; tries++)
                {
                    int cand = tiles[rng.Range(0, tiles.Count)];
                    int d = int.MaxValue;
                    foreach (int s in seeds) d = Math.Min(d, grid.Distance(cand, s));
                    if (d > bestDist) { bestDist = d; best = cand; }
                }
                if (!seeds.Contains(best)) seeds.Add(best);
            }

            var queue = new Queue<int>();
            int first = regions.Count;
            foreach (int s in seeds)
            {
                int idx = regions.Count;
                regions.Add(new RegionSetup { Id = idPrefix + "_" + idx, CityCol = grid.Col(s), CityRow = grid.Row(s), Population = 200000 + rng.Range(0, 800000) });
                regionOfTile[s] = idx;
                queue.Enqueue(s);
            }
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                for (int d = 0; d < 6; d++)
                {
                    int nb = grid.Neighbor(cur, d);
                    if (nb < 0 || !inSet.Contains(nb) || regionOfTile[nb] >= 0) continue;
                    regionOfTile[nb] = regionOfTile[cur];
                    queue.Enqueue(nb);
                }
            }
            // islands not reached from any seed become their own regions
            foreach (int t in tiles)
            {
                if (regionOfTile[t] >= 0) continue;
                int idx = regions.Count;
                regions.Add(new RegionSetup { Id = idPrefix + "_" + idx, CityCol = grid.Col(t), CityRow = grid.Row(t), Population = 50000 });
                regionOfTile[t] = idx; queue.Enqueue(t);
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    for (int d = 0; d < 6; d++)
                    {
                        int nb = grid.Neighbor(cur, d);
                        if (nb < 0 || !inSet.Contains(nb) || regionOfTile[nb] >= 0) continue;
                        regionOfTile[nb] = idx; queue.Enqueue(nb);
                    }
                }
            }
        }

        static void AssignCountries(HexGrid grid, MapData map, List<RegionSetup> regions, List<CountrySetup> countries, DeterministicRandom rng)
        {
            if (countries.Count == 0 || regions.Count == 0) return;
            // region adjacency
            var adj = new List<HashSet<int>>();
            for (int i = 0; i < regions.Count; i++) adj.Add(new HashSet<int>());
            for (int t = 0; t < grid.Count; t++)
            {
                int a = map.Region[t]; if (a < 0) continue;
                for (int d = 0; d < 6; d++)
                {
                    int nb = grid.Neighbor(t, d); if (nb < 0) continue;
                    int b = map.Region[nb];
                    if (b >= 0 && b != a) { adj[a].Add(b); adj[b].Add(a); }
                }
            }
            var owner = new int[regions.Count];
            for (int i = 0; i < owner.Length; i++) owner[i] = -1;
            var frontier = new List<Queue<int>>();
            var capitals = new List<int>();
            for (int c = 0; c < countries.Count && c < regions.Count; c++)
            {
                int best = -1, bestD = -1;
                for (int tries = 0; tries < 30; tries++)
                {
                    int cand = rng.Range(0, regions.Count);
                    if (owner[cand] >= 0) continue;
                    int candTile = grid.IndexOf(regions[cand].CityCol, regions[cand].CityRow);
                    int d = int.MaxValue;
                    foreach (int cap in capitals) d = Math.Min(d, grid.Distance(candTile, grid.IndexOf(regions[cap].CityCol, regions[cap].CityRow)));
                    if (adj[cand].Count == 0) d /= 4; // avoid tiny islands as capitals
                    if (d > bestD) { bestD = d; best = cand; }
                }
                if (best < 0) break;
                owner[best] = c; capitals.Add(best);
                countries[c].CapitalRegion = regions[best].Id;
                var q = new Queue<int>(); q.Enqueue(best); frontier.Add(q);
            }
            // round-robin growth; minors stop early
            bool grew = true;
            int round = 0;
            while (grew)
            {
                grew = false; round++;
                for (int c = 0; c < frontier.Count; c++)
                {
                    if (countries[c].Minor && round > 2) continue;
                    var q = frontier[c];
                    int steps = q.Count;
                    for (int s = 0; s < steps; s++)
                    {
                        int cur = q.Dequeue();
                        foreach (int nb in adj[cur])
                            if (owner[nb] < 0) { owner[nb] = c; q.Enqueue(nb); grew = true; }
                    }
                }
            }
            for (int i = 0; i < regions.Count; i++)
            {
                regions[i].Owner = owner[i] >= 0 ? countries[owner[i]].Tag : null;
                if (owner[i] >= 0 && regions[i].Id == countries[owner[i]].CapitalRegion)
                {
                    regions[i].Population *= 3;
                    regions[i].Buildings["civilian_industry"] = 2;
                    regions[i].Buildings["military_industry"] = 1;
                }
            }
        }

        static int FindTerrain(Database db, bool water, string id)
        {
            for (int i = 0; i < db.Terrains.Count; i++)
                if (id != null ? db.Terrains[i].Id == id : db.Terrains[i].IsWater == water) return i;
            return 0;
        }

        static int PickLandTerrain(Database db, double h, double m, int fallback)
        {
            string id;
            if (h > 0.78) id = "mountains";
            else if (h > 0.55) id = "hills";
            else if (m > 0.68) id = h < 0.1 ? "marsh" : "forest";
            else if (m < 0.3) id = "desert";
            else id = m > 0.5 ? "grassland" : "plains";
            TerrainDef t;
            return db.TerrainById.TryGetValue(id, out t) ? t.Index : fallback;
        }

        /// <summary>Small deterministic 2D value noise (no UnityEngine.Mathf.PerlinNoise in the sim).</summary>
        sealed class ValueNoise
        {
            readonly ulong seed;
            public ValueNoise(ulong seed) { this.seed = seed; }

            double Hash(int x, int y)
            {
                ulong h = seed ^ ((ulong)(uint)x * 0x9E3779B1UL) ^ ((ulong)(uint)y * 0x85EBCA77UL);
                h ^= h >> 33; h *= 0xff51afd7ed558ccdUL; h ^= h >> 33; h *= 0xc4ceb9fe1a85ec53UL; h ^= h >> 33;
                return (h & 0xFFFFFF) / (double)0xFFFFFF;
            }

            double Noise(double x, double y)
            {
                int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
                double fx = x - x0, fy = y - y0;
                fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
                double a = Hash(x0, y0), b = Hash(x0 + 1, y0), c = Hash(x0, y0 + 1), d = Hash(x0 + 1, y0 + 1);
                return (a + (b - a) * fx) + ((c + (d - c) * fx) - (a + (b - a) * fx)) * fy;
            }

            public double Fractal(double x, double y, int octaves)
            {
                double sum = 0, amp = 1, norm = 0, freq = 1;
                for (int o = 0; o < octaves; o++) { sum += Noise(x * freq, y * freq) * amp; norm += amp; amp *= 0.5; freq *= 2; }
                return sum / norm;
            }
        }
    }
}
