using System.Collections.Generic;

namespace GS.Core
{
    // Standing fronts (a front the player makes in peace against a neighbour) and the auto-cover policy.

    /// <summary>Creates a standing front against a neighbouring country. It is kept in peace and becomes the war front when war starts (stance stays Hold).</summary>
    public sealed class CreateStandingFrontCommand : CommandBase
    {
        public int Neighbour;

        public override string Validate(Simulation sim)
        {
            var t = sim.Country(Neighbour);
            if (t == null || !t.Alive || Neighbour == CountryIndex) return "bad_target";
            if (!DiplomacySystem.Neighbors(sim, CountryIndex).Contains(Neighbour)) return "not_neighbour";
            var f = FrontSystem.FindFront(sim, CountryIndex, Neighbour);
            if (f != null && f.Standing) return "front_exists";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            var f = FrontSystem.FindFront(sim, CountryIndex, Neighbour);
            if (f == null) { f = new FrontState { Id = sim.State.NextFrontId++, Owner = CountryIndex, Enemy = Neighbour }; sim.State.Fronts.Add(f); }
            f.Standing = true;   // an existing war front just becomes standing: it stays after the war
            sim.Cache.FrontsDirty = true;
            FrontSystem.EnsureFresh(sim);
        }
    }

    /// <summary>Removes a standing front. In war the front stays as a war front (it only stops being standing); in peace its divisions are released.</summary>
    public sealed class RemoveStandingFrontCommand : CommandBase
    {
        public int Neighbour;

        public override string Validate(Simulation sim)
        {
            var f = FrontSystem.FindFront(sim, CountryIndex, Neighbour);
            return f == null || !f.Standing ? "unknown_front" : null;
        }

        public override void Execute(Simulation sim)
        {
            var f = FrontSystem.FindFront(sim, CountryIndex, Neighbour);
            f.Standing = false;
            if (!sim.AtWar(CountryIndex, Neighbour))
            {
                foreach (var d in f.Directions) foreach (var u in sim.State.Units) if (u.Direction == d.Id) u.Direction = 0;
                sim.State.Fronts.Remove(f);
            }
            sim.Cache.FrontsDirty = true;
            FrontSystem.EnsureFresh(sim);
        }
    }

    /// <summary>Switches auto-cover borders on or off for the country.</summary>
    public sealed class SetAutoCoverCommand : CommandBase
    {
        public bool On;
        public override string Validate(Simulation sim) { return null; }
        public override void Execute(Simulation sim) { C(sim).AutoCover = On; }
    }
}
