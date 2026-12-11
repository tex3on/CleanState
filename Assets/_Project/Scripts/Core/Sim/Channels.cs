namespace GS.Core
{
    /// <summary>
    /// Modifier channels for combat: every source (national spirits, techs, laws, trenches, experience, main operation,
    /// and later season/doctrine) adds a fraction; the result is 1 + sum. FOUNDATION: season and doctrine are stubs returning 0.
    /// Add a new source by adding one term here and one key to Modifiers.Known.
    /// </summary>
    public static class Channels
    {
        public static long Attack(Simulation sim, UnitState u)
        {
            var c = sim.State.Countries[u.Owner];
            long m = c.Mod(Modifiers.AttackFactor) + Experience(sim, u) + Season(sim, u) + Doctrine(sim, c, true) + Commanders.ModsFor(sim, u).Attack;
            if (u.Direction != 0)
            {
                FrontState f; var d = FrontSystem.DirectionById(sim, u.Direction, out f);
                if (d != null && d.Main) m += Fx.FromDouble(sim.Db.Rules.MainOpAttackBonus);
            }
            return Floor(Fx.One + m);
        }

        public static long Defense(Simulation sim, UnitState u, int tile)
        {
            var c = sim.State.Countries[u.Owner];
            long m = c.Mod(Modifiers.DefenseFactor) + Experience(sim, u) + u.Trench + Season(sim, u) + Doctrine(sim, c, false) + Commanders.ModsFor(sim, u).Defense;
            if (sim.State.Tiles[tile].Owner == u.Owner) m += c.Mod(Modifiers.HomeDefense);   // spirits like "defend the homeland"
            m += Scars.DefenceBonus(sim, u.Owner, tile);   // old trenches of a battlefield scar (and the Old Trenches card)
            return Floor(Fx.One + m);
        }

        public static long Experience(Simulation sim, UnitState u)
        {
            var r = sim.Db.Rules;
            return Fx.Mul(Fx.FromDouble(r.ExperienceBonusMax), Fx.Div(u.Experience, Fx.FromDouble(r.ExperienceMax)));
        }

        /// <summary>STUB (deferred by design): weather and seasons.</summary>
        public static long Season(Simulation sim, UnitState u) { return 0; }

        /// <summary>STUB (deferred by design): doctrines.</summary>
        public static long Doctrine(Simulation sim, CountryState c, bool attacking) { return 0; }

        static long Floor(long v) { return v < 100 ? 100 : v; }
    }
}
