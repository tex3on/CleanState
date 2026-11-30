using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// The winner side of a war ends it and takes regions of the losing side, paid with war score (PeaceDeal.cs). CountryIndex must be in the war;
    /// its side is the winner. Regions may be empty (the war just ends, occupied land goes back). The losing side has no say: the score is the price.
    /// Errors: unknown_war, not_in_war, bad_region, duplicate_region, not_enemy_region, leaves_nothing, score_too_low.
    /// </summary>
    public sealed class PeaceDealCommand : CommandBase
    {
        public int War;                                      // WarState.Id
        public List<int> Regions = new List<int>();          // region indexes owned by countries of the other side

        public override string Validate(Simulation sim) { return PeaceDeal.Validate(sim, CountryIndex, War, Regions); }

        public override void Execute(Simulation sim) { PeaceDeal.Execute(sim, CountryIndex, War, Regions); }
    }
}
