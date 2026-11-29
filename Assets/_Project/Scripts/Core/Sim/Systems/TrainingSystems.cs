namespace GS.Core
{
    /// <summary>
    /// Training: a division on its own, supplied tile spends money and manpower every day and gains experience.
    /// It ends when the days run out, the experience cap is reached, a battle starts or the tile is lost.
    /// A day the country cannot pay (or the division is out of supply) is skipped, not lost.
    /// Movement is blocked in MovementSystem / MoveUnitsCommand / FrontSystem, not here.
    /// </summary>
    public sealed class TrainingSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            long money = Fx.FromDouble(rules.TrainingMoneyPerDay), cap = Fx.FromDouble(rules.TrainingExperienceCap);
            long perDay = Fx.FromDouble(rules.TrainingExperiencePerDay), xpMax = Fx.FromDouble(rules.ExperienceMax);
            int people = rules.TrainingManpowerPerDay;
            for (int i = 0; i < s.Units.Count; i++)
            {
                var u = s.Units[i];
                if (u.TrainingDays <= 0) continue;
                var c = s.Countries[u.Owner];
                if (!c.Alive || u.BattleId != 0 || CombatSystem.IsDefending(sim, u) || !IsOwnTile(s, u)) { u.TrainingDays = 0; continue; }   // interrupted
                if (!u.Supplied || c.Money < money || c.Manpower < people) continue;                                                        // paused today
                c.Money -= money; c.Manpower -= people;
                long gain = Fx.Mul(perDay, Fx.One + c.Mod(Modifiers.ExperienceGain));
                long ceiling = u.Experience > cap ? u.Experience : cap;   // never lowers experience earned in battle
                u.Experience = Fx.Clamp(u.Experience + gain, 0, ceiling < xpMax ? ceiling : xpMax);
                u.TrainingDays--;
                if (u.Experience >= cap) u.TrainingDays = 0;
            }
        }

        public static bool IsOwnTile(GameState s, UnitState u)
        {
            var t = s.Tiles[u.Tile];
            return t.Owner == u.Owner && t.Controller == u.Owner;
        }
    }

    /// <summary>
    /// Reinforcement priority (UnitState.Reinforce): an idle, supplied division below full strength recovers extra strength
    /// every day, paid from the manpower pool in proportion to the division's size. The free natural recovery
    /// (strengthRecoveryPerDay in SupplySystem) always runs; this is the paid fast lane on top of it.
    /// </summary>
    public sealed class ReinforcementSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State;
            long perDay = Fx.FromDouble(sim.Db.Rules.ReinforceStrengthPerDay);
            if (perDay <= 0) return;
            for (int i = 0; i < s.Units.Count; i++)
            {
                var u = s.Units[i];
                if (!u.Reinforce || !u.Supplied || u.Path.Count > 0 || u.BattleId != 0) continue;
                var st = Divisions.StatsOf(sim, u);
                if (u.Strength >= st.MaxStrength || st.MaxStrength <= 0) continue;
                if (CombatSystem.IsDefending(sim, u)) continue;
                var c = s.Countries[u.Owner];
                long extra = st.MaxStrength - u.Strength; if (extra > perDay) extra = perDay;
                long cost = st.Manpower * extra / st.MaxStrength;          // people: the division's manpower x the share of strength restored
                if (cost > c.Manpower) { extra = cost > 0 ? extra * c.Manpower / cost : 0; cost = c.Manpower; }
                if (extra <= 0) continue;
                u.Strength += extra; c.Manpower -= cost;
            }
        }
    }
}
