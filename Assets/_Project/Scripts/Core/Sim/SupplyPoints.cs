namespace GS.Core
{
    /// <summary>
    /// Tile supply points: a supply source built by command on an own, controlled land tile. Counts the construction days down;
    /// SupplySystem uses finished points as BFS sources. A finished point follows the controller of its tile (Simulation.SetController): a captured hub works for the
    /// captor with the occupation debuff (Occupied), and goes back with the tile; one still under construction is lost with the tile.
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

        /// <summary>
        /// A hub held by a country that does not own its tile (it was captured and the land is not theirs yet): half the range, no development bonus. Derived from the
        /// tile owner against the hub holder, nothing is saved: a peace deal / annexation (the tile becomes the holder's) or a liberation (the hub goes back to the owner) ends it.
        /// </summary>
        public static bool Occupied(Simulation sim, SupplyPointState sp)
        {
            int owner = sim.State.Tiles[sp.Tile].Owner;
            return owner >= 0 && owner != sp.Owner;
        }

        /// <summary>Range in standard steps (without the country's supply_range modifier): base + development of the tile's region, development part capped; an occupied hub has no development bonus.</summary>
        public static int Range(Simulation sim, SupplyPointState sp)
        {
            var rules = sim.Db.Rules;
            if (Occupied(sim, sp)) return rules.SupplyPointBaseRange;
            int region = sim.State.Tiles[sp.Tile].Region;
            int dev = region >= 0 ? sim.State.Regions[region].Development : 0;
            int bonus = dev * rules.SupplyPointRangePerDevelopment;
            if (bonus > rules.SupplyPointMaxDevelopmentBonus) bonus = rules.SupplyPointMaxDevelopmentBonus;
            return rules.SupplyPointBaseRange + bonus;
        }

        /// <summary>Range including the holder's supply_range modifier (counted in standard steps, like the capital's); an occupied hub gets half of it (rounded down, at least 1).</summary>
        public static int EffectiveRange(Simulation sim, SupplyPointState sp)
        {
            int full = Range(sim, sp) + (int)(sim.State.Countries[sp.Owner].Mod(Modifiers.SupplyRange) / Fx.One);
            return Occupied(sim, sp) ? System.Math.Max(1, full / 2) : full;
        }

        public static long CostMoney(Simulation sim) { return Fx.FromDouble(sim.Db.Rules.SupplyPointCostMoney); }

        /// <summary>Hubs of a country on its own land (the country limit): a captured hub is not counted, it does not use up what the country may build.</summary>
        public static int CountOf(Simulation sim, int country)
        {
            int n = 0;
            foreach (var sp in sim.State.SupplyPoints) if (sp.Owner == country && sim.State.Tiles[sp.Tile].Owner == country) n++;
            return n;
        }

        /// <summary>Hubs of a country on land it does not own (captured and still held).</summary>
        public static int CapturedCount(Simulation sim, int country)
        {
            int n = 0;
            foreach (var sp in sim.State.SupplyPoints) if (sp.Owner == country && sim.State.Tiles[sp.Tile].Owner != country) n++;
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
