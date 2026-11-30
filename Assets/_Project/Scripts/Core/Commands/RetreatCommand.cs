using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Withdraw the given divisions to the nearest own/allied supplied tile of the supply network (Retreat.cs). They may walk through hostile tiles without
    /// capturing them but cannot attack. Allowed only under the retreat conditions (low organization, cut off, stuck in a closed big-city region).
    /// Errors: no_units, retreat_not_needed (nobody meets a condition, or all are at home / already retreating), retreat_no_path (some need it but none has a way home).
    /// A mixed selection retreats the divisions that need and can, the rest keep their orders.
    /// </summary>
    public sealed class RetreatCommand : CommandBase
    {
        public List<int> UnitIds = new List<int>();

        public override string Validate(Simulation sim)
        {
            bool any = false, needed = false;
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != CountryIndex) continue;
                any = true;
                if (Retreat.Need(sim, u) == null) continue;
                needed = true;
                if (Retreat.FindPath(sim, u) != null) return null;
            }
            if (!any) return "no_units";
            return needed ? "retreat_no_path" : "retreat_not_needed";
        }

        public override void Execute(Simulation sim)
        {
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != CountryIndex) continue;
                Retreat.Begin(sim, u, true);
            }
        }
    }
}
