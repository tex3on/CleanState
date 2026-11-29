namespace GS.Core
{
    /// <summary>
    /// Tile supply points: a supply source built by command on an own, controlled land tile. Counts the construction days down;
    /// SupplySystem uses finished points as BFS sources; Simulation.SetController destroys a point when its tile changes hands.
    /// </summary>
    public sealed class SupplyPointSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            // list order = ascending Id (points are only appended), so the order is deterministic
            foreach (var sp in sim.State.SupplyPoints)
            {
                if (sp.DaysLeft <= 0) continue;
                if (--sp.DaysLeft == 0) { sim.Emit(SimEventType.SupplyPointBuilt, sp.Owner, sp.Tile, null); sim.Cache.InvalidateNetwork(); }
            }
        }

        /// <summary>Range in standard steps (without the country's supply_range modifier): base + development of the tile's region, development part capped.</summary>
        public static int Range(Simulation sim, SupplyPointState sp)
        {
            var rules = sim.Db.Rules;
            int region = sim.State.Tiles[sp.Tile].Region;
            int dev = region >= 0 ? sim.State.Regions[region].Development : 0;
            int bonus = dev * rules.SupplyPointRangePerDevelopment;
            if (bonus > rules.SupplyPointMaxDevelopmentBonus) bonus = rules.SupplyPointMaxDevelopmentBonus;
            return rules.SupplyPointBaseRange + bonus;
        }

        /// <summary>Range including the owner's supply_range modifier (counted in standard steps, like the capital's).</summary>
        public static int EffectiveRange(Simulation sim, SupplyPointState sp)
        {
            return Range(sim, sp) + (int)(sim.State.Countries[sp.Owner].Mod(Modifiers.SupplyRange) / Fx.One);
        }

        public static long CostMoney(Simulation sim) { return Fx.FromDouble(sim.Db.Rules.SupplyPointCostMoney); }

        public static int CountOf(Simulation sim, int country)
        {
            int n = 0;
            foreach (var sp in sim.State.SupplyPoints) if (sp.Owner == country) n++;
            return n;
        }

        public static int CountInRegion(Simulation sim, int region)
        {
            int n = 0;
            foreach (var sp in sim.State.SupplyPoints) if (sim.State.Tiles[sp.Tile].Region == region) n++;
            return n;
        }
    }
}
