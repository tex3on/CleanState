using System;
using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>Turns definitions + scenario (+ map) into a fresh GameState at the start date.</summary>
    public static class ScenarioBuilder
    {
        public static GameState Build(Database db, ScenarioDef scenario, MapData map)
        {
            List<RegionSetup> regions = scenario.Regions;
            if (map == null)
            {
                var gen = MapBuilder.Generate(db, scenario);
                map = gen.Map;
                regions = gen.Regions;
            }

            var mgraph = MapGraph.FromMapData(map);
            var s = new GameState
            {
                ScenarioId = scenario.Id,
                Date = new GameDate(scenario.StartYear, scenario.StartMonth, scenario.StartDay),
                Rng = new DeterministicRandom(scenario.Seed ^ 0xA5A5A5A5UL),
                MapWidth = map.Width, MapHeight = map.Height, Graph = mgraph,
                Tiles = new TileState[mgraph.Count]
            };
            var grid = new TileGraph(mgraph);

            // countries
            var tagToIndex = new Dictionary<string, int>();
            for (int i = 0; i < scenario.Countries.Count; i++)
            {
                var cs = scenario.Countries[i];
                var c = new CountryState
                {
                    Index = i, Tag = cs.Tag, Color = cs.Color, Ideology = cs.Ideology, Minor = cs.Minor, Era = cs.StartEra,
                    Money = Fx.FromDouble(cs.StartMoney), PoliticalPower = Fx.FromDouble(cs.StartPoliticalPower),
                    Stability = Fx.FromDouble(db.Rules.StartingStability), ResearchSlots = db.Rules.ResearchSlots,
                    FocusTree = cs.FocusTree, Manpower = 20000, CannotDeclareWar = cs.CannotDeclareWar
                };
                foreach (var t in cs.StartTechs) c.Techs.Add(t);
                s.Countries.Add(c);
                tagToIndex[cs.Tag] = i;
            }

            // tiles (map palettes may be ordered differently from the current defs -> remap by id)
            var terrainRemap = new int[map.TerrainPalette.Count];
            for (int i = 0; i < terrainRemap.Length; i++)
            {
                TerrainDef t;
                if (!db.TerrainById.TryGetValue(map.TerrainPalette[i], out t)) throw new InvalidOperationException("map uses unknown terrain " + map.TerrainPalette[i]);
                terrainRemap[i] = t.Index;
            }
            var resourceRemap = new int[map.ResourcePalette.Count];
            for (int i = 0; i < resourceRemap.Length; i++)
            {
                ResourceDef r;
                resourceRemap[i] = db.ResourceById.TryGetValue(map.ResourcePalette[i], out r) ? r.Index : -1;
            }
            for (int i = 0; i < s.Tiles.Length; i++)
            {
                s.Tiles[i] = new TileState
                {
                    Terrain = terrainRemap[map.Terrain[i]],
                    Region = map.Region != null ? map.Region[i] : -1,
                    Resource = map.Resource != null && map.Resource[i] >= 0 ? resourceRemap[map.Resource[i]] : -1,
                    Owner = -1, Controller = -1
                };
            }

            // regions
            for (int i = 0; i < regions.Count; i++)
            {
                var rs = regions[i];
                int owner = rs.Owner != null && tagToIndex.ContainsKey(rs.Owner) ? tagToIndex[rs.Owner] : -1;
                var r = new RegionState { Id = rs.Id, Owner = owner, Population = rs.Population, Controller = owner, BigCity = rs.BigCity };
                foreach (var kv in rs.Buildings) r.Buildings[kv.Key] = kv.Value;
                s.Regions.Add(r);
            }
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                int ri = s.Tiles[t].Region;
                if (ri < 0 || ri >= s.Regions.Count) { s.Tiles[t].Region = -1; continue; }
                var r = s.Regions[ri];
                r.Tiles.Add(t);
                s.Tiles[t].Owner = r.Owner; s.Tiles[t].Controller = r.Owner;
            }
            for (int i = 0; i < regions.Count; i++)
            {
                var r = s.Regions[i];
                int city = regions[i].CityTile >= 0 ? regions[i].CityTile : (regions[i].CityCol >= 0 && regions[i].CityRow >= 0 && regions[i].CityCol < map.Width && regions[i].CityRow < map.Height ? regions[i].CityRow * map.Width + regions[i].CityCol : -1);
                if (city >= s.Tiles.Length) city = -1;
                r.CityTile = city >= 0 && s.Tiles[city].Region == i ? city : (r.Tiles.Count > 0 ? r.Tiles[0] : -1);
            }

            // big-city zones: the city hex + its ring inside the region
            for (int i = 0; i < s.Regions.Count; i++)
            {
                var r = s.Regions[i];
                if (!r.BigCity || r.CityTile < 0) { r.BigCity = false; continue; }
                r.CityZone.Add(r.CityTile);
                for (int d = 0; d < TileGraph.MaxDegree; d++) { int nb = grid.Neighbor(r.CityTile, d); if (nb >= 0 && s.Tiles[nb].Region == i) r.CityZone.Add(nb); }
            }
            BuildLinks(s, grid);
            BuildSeaZones(db, s, grid, map);

            // capitals: setup value, else the most populous region
            for (int i = 0; i < s.Countries.Count; i++)
            {
                var c = s.Countries[i]; var cs = scenario.Countries[i];
                c.CapitalRegion = -1;
                for (int ri = 0; ri < s.Regions.Count; ri++) if (s.Regions[ri].Id == cs.CapitalRegion && s.Regions[ri].Owner == i) c.CapitalRegion = ri;
                if (c.CapitalRegion < 0)
                {
                    long best = -1;
                    for (int ri = 0; ri < s.Regions.Count; ri++)
                        if (s.Regions[ri].Owner == i && s.Regions[ri].Population > best) { best = s.Regions[ri].Population; c.CapitalRegion = ri; }
                }
                if (c.CapitalRegion < 0) c.Alive = false; // country without land (e.g. a future releasable)
                if (cs.StartStability >= 0) c.Stability = Fx.FromDouble(cs.StartStability);
                if (c.CapitalRegion >= 0)
                {
                    var cap = s.Regions[c.CapitalRegion];
                    foreach (var kv in cs.CapitalBuildings) cap.Buildings[kv.Key] = cap.BuildingCount(kv.Key) + kv.Value;
                }
                if (cs.Population > 0 && c.CapitalRegion >= 0)
                {
                    long weightSum = 0;
                    for (int ri = 0; ri < s.Regions.Count; ri++)
                        if (s.Regions[ri].Owner == i) weightSum += s.Regions[ri].Tiles.Count * (ri == c.CapitalRegion ? 2 : 1);
                    for (int ri = 0; ri < s.Regions.Count; ri++)
                        if (s.Regions[ri].Owner == i && weightSum > 0)
                            s.Regions[ri].Population = Math.Max(1000, cs.Population * s.Regions[ri].Tiles.Count * (ri == c.CapitalRegion ? 2 : 1) / weightSum);
                }

                foreach (var sp in cs.Spirits) if (!c.Spirits.Contains(sp)) c.Spirits.Add(sp);   // effects applied in StartGame

                // laws: scenario value or the group default
                foreach (var law in db.Laws) if (law.Default && !c.Laws.ContainsKey(law.Group)) c.Laws[law.Group] = law.Id;
                foreach (var kv in cs.Laws) c.Laws[kv.Key] = kv.Value;
            }

            // diplomacy
            foreach (var kv in scenario.Relations)
            {
                var parts = kv.Key.Split('|');
                if (parts.Length == 2 && tagToIndex.ContainsKey(parts[0]) && tagToIndex.ContainsKey(parts[1]))
                    s.Relations[GameState.PairKey(tagToIndex[parts[0]], tagToIndex[parts[1]])] = kv.Value;
            }
            foreach (var al in scenario.Alliances)
            {
                var list = new List<int>();
                foreach (var tag in al) if (tagToIndex.ContainsKey(tag)) list.Add(tagToIndex[tag]);
                if (list.Count > 1) s.Alliances.Add(list);
            }
            foreach (var w in scenario.Wars)
            {
                var war = new WarState { Id = s.NextWarId++, Started = s.Date };
                foreach (var tag in w.Attackers) if (tagToIndex.ContainsKey(tag)) war.Attackers.Add(tagToIndex[tag]);
                foreach (var tag in w.Defenders) if (tagToIndex.ContainsKey(tag)) war.Defenders.Add(tagToIndex[tag]);
                if (war.Attackers.Count > 0 && war.Defenders.Count > 0) s.Wars.Add(war);
            }
            PlaceStartSupplyPoints(db, scenario, s, tagToIndex);
            Commanders.Generate(db, s, scenario.Seed);
            return s;
        }

        /// <summary>Roads/rails between every pair of land-adjacent regions. Start level comes from the regions' development.</summary>
        /// <summary>
        /// The start hubs of scenario.supplyPoints become finished supply points (DaysLeft 0, no money). A bad entry is a data error and stops the start loudly:
        /// a tile out of range, water, a tile the country does not own, two hubs on one tile, more than rules.supplyPointMaxPerRegion in a region.
        /// The per-country limit is not checked here: it limits what a country BUILDS (BuildSupplyPointCommand), not what it starts with.
        /// </summary>
        static void PlaceStartSupplyPoints(Database db, ScenarioDef scenario, GameState s, Dictionary<string, int> tagToIndex)
        {
            var perRegion = new Dictionary<int, int>(); var used = new HashSet<int>();
            foreach (var sp in scenario.SupplyPoints)
            {
                int owner;
                if (sp.Tile < 0 || sp.Tile >= s.Tiles.Length) throw new InvalidOperationException("start supply point: tile " + sp.Tile + " does not exist");
                if (sp.Owner == null || !tagToIndex.TryGetValue(sp.Owner, out owner)) throw new InvalidOperationException("start supply point: unknown country " + sp.Owner);
                var t = s.Tiles[sp.Tile];
                if (db.Terrains[t.Terrain].IsWater || t.Owner != owner || t.Controller != owner) throw new InvalidOperationException("start supply point: tile " + sp.Tile + " is not a land tile of " + sp.Owner);
                if (!used.Add(sp.Tile)) throw new InvalidOperationException("start supply point: two points on tile " + sp.Tile);
                int n; perRegion.TryGetValue(t.Region, out n);
                if (t.Region >= 0 && n >= db.Rules.SupplyPointMaxPerRegion) throw new InvalidOperationException("start supply point: region of tile " + sp.Tile + " already has " + n);
                perRegion[t.Region] = n + 1;
                s.SupplyPoints.Add(new SupplyPointState { Id = s.NextSupplyPointId++, Tile = sp.Tile, Owner = owner, DaysLeft = 0 });
            }
        }

        static void BuildLinks(GameState s, TileGraph grid)
        {
            var seen = new HashSet<long>();
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                int ra = s.Tiles[t].Region;
                if (ra < 0) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = grid.Neighbor(t, d);
                    if (nb < 0) continue;
                    int rb = s.Tiles[nb].Region;
                    if (rb < 0 || rb == ra) continue;
                    int a = ra < rb ? ra : rb, b = ra < rb ? rb : ra;
                    if (!seen.Add((long)a * 100000 + b)) continue;
                    var A = s.Regions[a]; var B = s.Regions[b];
                    var link = new RegionLink { A = a, B = b, Road = (A.Development + B.Development) / 4 };
                    if (A.BigCity && B.BigCity) { if (link.Road < 2) link.Road = 2; link.Rail = 1; }
                    if (link.Road > 3) link.Road = 3;
                    s.Links.Add(link);
                }
            }
            s.Links.Sort((x, y) => x.A != y.A ? x.A.CompareTo(y.A) : x.B.CompareTo(y.B));
        }

        static void BuildSeaZones(Database db, GameState s, TileGraph grid, MapData map)
        {
            if (map.SeaZones != null)
            {
                // map v2: sea zones are a pure graph; the tiles of a zone are its coast tiles
                for (int z = 0; z < map.SeaZones.Count; z++)
                {
                    var zd = map.SeaZones[z]; var zs = new SeaZoneState { Id = z };
                    zs.Neighbors.AddRange(zd.Neighbors); zs.Neighbors.Sort();
                    zs.Tiles.AddRange(zd.CoastTiles);
                    foreach (int t in zd.CoastTiles) { int rg = s.Tiles[t].Region; if (rg >= 0 && !zs.CoastRegions.Contains(rg)) zs.CoastRegions.Add(rg); }
                    zs.CoastRegions.Sort();
                    s.SeaZones.Add(zs);
                }
                return;
            }
            if (map.SeaZone == null) return;
            int count = 0;
            for (int i = 0; i < map.SeaZone.Length; i++) if (map.SeaZone[i] + 1 > count) count = map.SeaZone[i] + 1;
            for (int z = 0; z < count; z++) s.SeaZones.Add(new SeaZoneState { Id = z });
            for (int t = 0; t < map.SeaZone.Length; t++) if (map.SeaZone[t] >= 0) s.SeaZones[map.SeaZone[t]].Tiles.Add(t);
            for (int t = 0; t < map.SeaZone.Length; t++)
            {
                int z = map.SeaZone[t];
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = grid.Neighbor(t, d);
                    if (nb < 0) continue;
                    if (z >= 0)
                    {
                        int z2 = map.SeaZone[nb];
                        if (z2 >= 0 && z2 != z && !s.SeaZones[z].Neighbors.Contains(z2)) s.SeaZones[z].Neighbors.Add(z2);
                        int reg = s.Tiles[nb].Region;
                        if (reg >= 0 && !s.SeaZones[z].CoastRegions.Contains(reg)) s.SeaZones[z].CoastRegions.Add(reg);
                    }
                }
            }
            foreach (var z in s.SeaZones) { z.Neighbors.Sort(); z.CoastRegions.Sort(); }
        }

        /// <summary>Creates the Simulation and applies start-of-game effects (laws, ideology, techs, starting armies).</summary>
        public static Simulation StartGame(Database db, GameState state, ScenarioDef scenario = null, int defaultStartingUnits = 2)
        {
            var sim = new Simulation(db, state);
            foreach (var c in state.Countries)
            {
                foreach (var kv in c.Laws) { LawDef l; if (db.LawById.TryGetValue(kv.Value, out l)) sim.ApplyEffects(c, l.Effects); }
                IdeologyDef ide;
                if (db.IdeologyById.TryGetValue(c.Ideology, out ide)) sim.ApplyEffects(c, ide.Effects);
                foreach (var t in c.Techs) { TechDef td; if (db.TechById.TryGetValue(t, out td)) sim.ApplyEffects(c, td.Effects); }
                while (c.Research.Count < c.ResearchSlots) c.Research.Add(new ResearchSlot());

                foreach (var sp in new List<string>(c.Spirits)) { c.Spirits.Remove(sp); sim.AddSpirit(c, sp); }

                if (!c.Alive || c.CapitalRegion < 0) continue;
                int template = Divisions.EnsureDefaults(sim, c);
                if (template < 0) continue;
                int city = state.Regions[c.CapitalRegion].CityTile;
                int count = scenario != null && c.Index < scenario.Countries.Count ? scenario.Countries[c.Index].StartingUnits : defaultStartingUnits;
                for (int k = 0; k < count; k++)
                {
                    // spread the starting army over the capital and its neighbours (max units per hex)
                    int tile = city;
                    int soft = sim.StackSoft(city);
                    if (k >= soft)
                    {
                        var ring = new List<int>();
                        for (int d = 0; d < TileGraph.MaxDegree; d++)
                        {
                            int nb = sim.Graph.Neighbor(city, d);
                            if (nb >= 0 && sim.CanEnter(c.Index, nb) && state.Tiles[nb].Controller == c.Index) ring.Add(nb);
                        }
                        if (ring.Count > 0) tile = ring[(k / soft - 1) % ring.Count];
                    }
                    sim.SpawnUnit(c.Index, template, tile);
                }
            }
            Cycles.Begin(sim);   // the counters of the first cycle (kept in every mode)
            sim.Events.Clear();
            return sim;
        }
    }
}
