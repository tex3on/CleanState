namespace GS.Core
{
    /// <summary>Builds a supply point on an own, controlled land tile: money now, DaysLeft = rules.SupplyPointBuildDays.</summary>
    public sealed class BuildSupplyPointCommand : CommandBase
    {
        public int Tile;

        public override string Validate(Simulation sim)
        {
            var s = sim.State;
            if (Tile < 0 || Tile >= s.Tiles.Length) return "bad_tile";
            var c = C(sim);
            var t = s.Tiles[Tile];
            if (!c.Alive || sim.Db.Terrains[t.Terrain].IsWater || t.Owner != CountryIndex || t.Controller != CountryIndex) return "not_your_tile";
            if (sim.Cache.SupplyPointAt(Tile) != null) return "already_has_point";
            var rules = sim.Db.Rules;
            if (t.Region >= 0 && SupplyPointSystem.CountInRegion(sim, t.Region) >= rules.SupplyPointMaxPerRegion) return "region_limit";
            if (SupplyPointSystem.CountOf(sim, CountryIndex) >= rules.SupplyPointMaxPerCountry) return "country_limit";
            if (c.Money < SupplyPointSystem.CostMoney(sim)) return "no_money";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            var s = sim.State;
            C(sim).Money -= SupplyPointSystem.CostMoney(sim);
            var sp = new SupplyPointState { Id = s.NextSupplyPointId++, Tile = Tile, Owner = CountryIndex, DaysLeft = sim.Db.Rules.SupplyPointBuildDays };
            s.SupplyPoints.Add(sp);
            sim.Cache.AddSupplyPoint(sp);
        }
    }

    /// <summary>Own removal of a supply point (no refund).</summary>
    public sealed class RemoveSupplyPointCommand : CommandBase
    {
        public int Tile;

        public override string Validate(Simulation sim)
        {
            if (Tile < 0 || Tile >= sim.State.Tiles.Length) return "bad_tile";
            var sp = sim.Cache.SupplyPointAt(Tile);
            if (sp == null || sp.Owner != CountryIndex) return "no_supply_point";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            sim.RemoveSupplyPoint(sim.Cache.SupplyPointAt(Tile), "removed");
        }
    }
}
