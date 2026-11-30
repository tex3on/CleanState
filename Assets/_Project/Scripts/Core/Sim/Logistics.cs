using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Movement / supply costs that depend on development and region links, plus city sieges.
    /// One place for all "infrastructure" math so movement, pathfinding and supply stay consistent.
    /// </summary>
    public static class Logistics
    {
        /// <summary>Days-multiplier to enter tile `to` from tile `from` (Fx, 1000 = plains, no infrastructure).</summary>
        public static long StepCost(Simulation sim, int from, int to)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            var tile = s.Tiles[to];
            long cost = sim.Db.Terrains[tile.Terrain].MoveCostFx;
            int rt = tile.Region;
            if (cost > Fx.One && rt >= 0)
            {
                // development removes part of the terrain penalty (roads through hills, bridges over marsh...)
                long cut = Fx.FromDouble(rules.DevTerrainPenaltyCutPerLevel) * s.Regions[rt].Development;
                if (cut > 900) cut = 900;
                cost = Fx.One + Fx.Mul(cost - Fx.One, Fx.One - cut);
            }
            int rf = s.Tiles[from].Region;
            if (rf >= 0 && rt >= 0 && rf != rt)
            {
                var link = sim.Cache.LinkOf(rf, rt);
                if (link != null)
                {
                    long bonus = link.Road * Fx.FromDouble(rules.RoadMoveBonusPerLevel) + link.Rail * Fx.FromDouble(rules.RailMoveBonusPerLevel);
                    if (bonus > 600) bonus = 600;
                    cost = Fx.Mul(cost, Fx.One - bonus);
                }
            }
            return cost < 400 ? 400 : cost;
        }

        /// <summary>Length of a step between two neighbouring tiles (Fx, 1000 = standard spacing), never below 0.3 so tiny tiles are not free to cross.</summary>
        public static long StepLength(Simulation sim, int from, int to)
        {
            for (int d = 0; d < TileGraph.MaxDegree; d++)
                if (sim.Graph.Neighbor(from, d) == to) { int v = sim.Graph.StepDistance(from, d); return v < 300 ? 300 : v; }
            long x = sim.Graph.DistFx(from, to); return x < 300 ? 300 : x;
        }

        /// <summary>Supply range spent entering `to` from `from`: 0 along a rail link, 2 on hard terrain with low development, else 1.</summary>
        public static int SupplyStepCost(Simulation sim, int from, int to)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            int rf = s.Tiles[from].Region, rt = s.Tiles[to].Region;
            if (rf >= 0 && rt >= 0 && rf != rt)
            {
                var link = sim.Cache.LinkOf(rf, rt);
                if (link != null && link.Rail > 0) return 0;
            }
            var terrain = sim.Db.Terrains[s.Tiles[to].Terrain];
            if (terrain.MoveCostFx >= 1500)
            {
                int dev = rt >= 0 ? s.Regions[rt].Development : 0;
                if (dev < rules.DevEasySupplyLevel) return 2;
            }
            return 1;
        }

        /// <summary>Cost of the next building of this type in a region that already has `existing` (queued + built).</summary>
        public static long BuildPoints(BuildingDef b, int existing) { return b.CostFx + Fx.Mul(b.CostFx, b.CostGrowthFx * existing); }
        public static long BuildMoney(BuildingDef b, int existing) { return b.CostMoneyFx + Fx.Mul(b.CostMoneyFx, b.CostGrowthFx * existing); }

        public static int FortOf(Simulation sim, RegionState r)
        {
            long fort = 0;
            foreach (var kv in r.Buildings)
            {
                BuildingDef bd;
                if (sim.Db.BuildingById.TryGetValue(kv.Key, out bd)) fort += bd.FortLevelFx * kv.Value;
            }
            return (int)(fort / Fx.One);
        }

        /// <summary>
        /// Called when a unit walks into a tile it does not control. Handles the big-city rules:
        /// the city hex is taken by siege (SiegeSystem), the ring and the oblast stay with their holder while the city holds.
        /// </summary>
        public static void Occupy(Simulation sim, UnitState u, int tile)
        {
            int nu = OccupyResult(sim, u.Owner, tile);
            if (nu >= 0) sim.SetController(tile, nu);
        }

        /// <summary>
        /// What walking into `tile` changes: the new controller (>= 0), or -1 when nothing changes (own or allied land, a country we are not at war with,
        /// the city hex of a big city before the siege decides, oblast and ring shielded by a held city). Shared by Occupy and the advance rule.
        /// </summary>
        public static int OccupyResult(Simulation sim, int owner, int tile)
        {
            var s = sim.State;
            int ctrl = s.Tiles[tile].Controller;
            if (ctrl == owner) return -1;
            if (ctrl >= 0 && !sim.AtWar(owner, ctrl)) return -1;   // ally's land: nothing changes
            if (ctrl < 0) return owner;

            int ri = s.Tiles[tile].Region;
            if (ri >= 0)
            {
                var r = s.Regions[ri];
                if (r.BigCity && r.CityTile >= 0)
                {
                    if (tile == r.CityTile) return -1;                                   // siege decides
                    if (s.Tiles[r.CityTile].Controller == ctrl) return -1;              // oblast/ring shielded by the held city
                }
            }
            return LiberatorOr(sim, owner, s.Tiles[tile].Owner);
        }

        static int LiberatorOr(Simulation sim, int unitOwner, int tileOwner)
        {
            return tileOwner >= 0 && (tileOwner == unitOwner || sim.Allied(tileOwner, unitOwner)) ? tileOwner : unitOwner;
        }

        /// <summary>The city of a big-city region falls: the city hex and everything of the region its holder still controlled change hands.</summary>
        public static void CaptureCity(Simulation sim, int regionIndex, int byCountry)
        {
            var s = sim.State; var r = s.Regions[regionIndex];
            int old = s.Tiles[r.CityTile].Controller;
            int nu = LiberatorOr(sim, byCountry, r.Owner);
            foreach (int t in r.Tiles) if (s.Tiles[t].Controller == old) sim.SetController(t, nu);
            r.SiegeProgress = 0; r.SiegeBy = -1;
            sim.Emit(SimEventType.Message, nu, regionIndex, "city_fell");
        }
    }

    /// <summary>Daily siege progress on big-city hexes. Enemy divisions standing on a city hex they walked into (no defenders left) besiege it.</summary>
    public sealed class SiegeSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                var r = s.Regions[ri];
                if (!r.BigCity || r.CityTile < 0) continue;
                int holder = s.Tiles[r.CityTile].Controller;
                if (holder < 0) continue;

                int besieger = -1, count = 0; long speed = 0;
                foreach (var u in sim.Cache.UnitsAt(r.CityTile))
                    if (sim.AtWar(u.Owner, holder) && !u.Retreating) { count++; if (besieger < 0) besieger = u.Owner; speed += sim.State.Countries[u.Owner].Mod(Modifiers.SiegeSpeed); }

                if (count == 0)
                {
                    if (r.SiegeProgress > 0) { r.SiegeProgress -= Fx.One; if (r.SiegeProgress <= 0) { r.SiegeProgress = 0; r.SiegeBy = -1; } }
                    continue;
                }
                if (count > 3) count = 3;
                long rate = Fx.FromDouble(rules.SiegePerDivisionPerDay) * count;
                rate = Fx.Mul(rate, Fx.One + (speed / (count < 1 ? 1 : count)));
                r.SiegeProgress += rate; r.SiegeBy = besieger;
                long needed = Fx.FromDouble(rules.SiegeBaseDays + rules.SiegeDaysPerFort * Logistics.FortOf(sim, r) + rules.SiegeDaysPerDevelopment * r.Development);
                if (r.SiegeProgress >= needed) Logistics.CaptureCity(sim, ri, besieger);
            }
        }
    }

    /// <summary>Region links: upgrades finish after LinkBuildDays.</summary>
    public sealed class LinkSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            foreach (var l in sim.State.Links)
            {
                if (l.Upgrading == 0) continue;
                if (--l.DaysLeft > 0) continue;
                if (l.Upgrading == 1) l.Road++; else l.Rail++;
                l.Upgrading = 0;
            }
        }
    }
}
