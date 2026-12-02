using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Disbands divisions in peace (stops their money and manpower upkeep; nothing is refunded). Not allowed at war (it would be a way to dodge the war
    /// score of a lost division) and not while a division is in battle. Errors: no_units, at_war, in_battle.
    /// </summary>
    public sealed class DisbandUnitsCommand : CommandBase
    {
        public List<int> UnitIds = new List<int>();

        public override string Validate(Simulation sim)
        {
            if (sim.IsAtAnyWar(CountryIndex)) return "at_war";
            bool any = false;
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != CountryIndex) continue;
                if (u.BattleId != 0) return "in_battle";
                any = true;
            }
            return any ? null : "no_units";
        }

        public override void Execute(Simulation sim)
        {
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != CountryIndex) continue;
                sim.DestroyUnit(u, "disbanded");
            }
        }
    }
}
