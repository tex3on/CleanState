namespace GS.Core
{
    /// <summary>
    /// The country takes one of the three legacy cards offered at the end of a cycle (Legacy.MakeOffer). With Rules.LegacyMaxCards cards already,
    /// Replace names the card it gives up. Valid only while the cycle is over (GameState.CycleOver) and the country has an offer.
    /// </summary>
    public sealed class ChooseLegacyCommand : CommandBase
    {
        public string Card;
        public string Replace;
        public override string Validate(Simulation sim) { return Legacy.ValidateChoice(sim, CountryIndex, Card, Replace); }
        public override void Execute(Simulation sim) { Legacy.ApplyChoice(sim, CountryIndex, Card, Replace); }
    }

    /// <summary>
    /// DEV ONLY (tests and the autotest; the game never sends it): sets world tension to Value (0..100). In Cycles mode 100 brings the Great Coming at once.
    /// </summary>
    public sealed class DevForceTensionCommand : CommandBase
    {
        public int Value = 100;
        public override string Validate(Simulation sim) { return Value < 0 || Value > 100 ? "bad_value" : (sim.State.CycleOver ? "cycle_over" : null); }
        public override void Execute(Simulation sim)
        {
            TensionSystem.Change(sim, Value * Fx.One - sim.State.Tension);
            Cycles.CheckGreatComing(sim);
        }
    }
}
