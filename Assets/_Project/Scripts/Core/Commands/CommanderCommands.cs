using System.Collections.Generic;

namespace GS.Core
{
    // ==========================================================================================
    //  Commanders, training and reinforcement. Every command touches only the issuing country's own commanders/divisions.
    //  Validate returns null or an error key (UI shows localization "err_<key>").
    // ==========================================================================================

    /// <summary>Puts a commander in charge of an army group. A commander already leading another army is moved; an army that already has a commander must be freed first.</summary>
    public sealed class AssignCommanderCommand : CommandBase
    {
        public int Commander;
        public int Army;   // ArmyGroup.Id

        public override string Validate(Simulation sim)
        {
            var c = C(sim);
            var cmd = Commanders.Find(c, Commander);
            if (cmd == null) return "unknown_commander";
            if (Army == 0 || DeleteGroupCommand.FindGroup(c, Army) == null) return "unknown_group";
            if (cmd.AssignedArmy == Army) return "already_assigned";
            if (Commanders.OfArmy(c, Army) != null) return "army_has_commander";
            return null;
        }

        public override void Execute(Simulation sim) { Commanders.Find(C(sim), Commander).AssignedArmy = Army; Commanders.EnforceLimit(sim, CountryIndex, Army); }
    }

    public sealed class UnassignCommanderCommand : CommandBase
    {
        public int Commander;

        public override string Validate(Simulation sim)
        {
            var cmd = Commanders.Find(C(sim), Commander);
            if (cmd == null) return "unknown_commander";
            return cmd.AssignedArmy == 0 ? "not_assigned" : null;
        }

        public override void Execute(Simulation sim) { Commanders.Find(C(sim), Commander).AssignedArmy = 0; }
    }

    /// <summary>
    /// Divisions on an own, supplied tile train for `Days` days: experience, paid daily in money and manpower (TrainingSystem).
    /// A training division cannot move. Training ends early at the experience cap, in battle, or when cancelled.
    /// </summary>
    public sealed class TrainDivisionsCommand : CommandBase
    {
        public List<int> UnitIds = new List<int>();
        public int Days;

        public override string Validate(Simulation sim)
        {
            var rules = sim.Db.Rules; var c = C(sim);
            if (Days < rules.TrainingMinDays || Days > rules.TrainingMaxDays) return "bad_days";
            if (UnitIds == null || UnitIds.Count == 0) return "no_units";
            long cap = Fx.FromDouble(rules.TrainingExperienceCap);
            var seen = new HashSet<int>();
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != CountryIndex) return "unknown_unit";
                if (!seen.Add(id)) continue;
                if (u.BattleId != 0 || CombatSystem.IsDefending(sim, u)) return "in_battle";
                if (!TrainingSystem.IsOwnTile(sim.State, u)) return "not_on_own_tile";
                if (u.TrainingDays > 0) return "already_training";
                if (u.Experience >= cap) return "fully_trained";
            }
            if (c.Money < Fx.FromDouble(rules.TrainingMoneyPerDay) * seen.Count) return "no_money";
            if (c.Manpower < (long)rules.TrainingManpowerPerDay * seen.Count) return "no_manpower";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != CountryIndex) continue;
                u.TrainingDays = Days;
                u.Path.Clear(); u.MoveProgress = 0;   // it stays where it is
            }
        }
    }

    /// <summary>Stops training; the experience earned so far is kept, the days not trained are not charged.</summary>
    public sealed class CancelTrainingCommand : CommandBase
    {
        public List<int> UnitIds = new List<int>();

        public override string Validate(Simulation sim)
        {
            if (UnitIds == null || UnitIds.Count == 0) return "no_units";
            bool any = false;
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != CountryIndex) return "unknown_unit";
                if (u.TrainingDays > 0) any = true;
            }
            return any ? null : "not_training";
        }

        public override void Execute(Simulation sim)
        {
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (sim.Cache.UnitById.TryGetValue(id, out u) && u.Owner == CountryIndex) u.TrainingDays = 0;
            }
        }
    }

    /// <summary>
    /// Reinforcement priority on/off. Divisions already recover strength for free when idle and supplied; a division with the
    /// priority recovers faster, paid from the manpower pool (ReinforcementSystem).
    /// </summary>
    public sealed class ReinforceCommand : CommandBase
    {
        public List<int> UnitIds = new List<int>();
        public bool On = true;

        public override string Validate(Simulation sim)
        {
            if (UnitIds == null || UnitIds.Count == 0) return "no_units";
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != CountryIndex) return "unknown_unit";
            }
            return null;
        }

        public override void Execute(Simulation sim)
        {
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (sim.Cache.UnitById.TryGetValue(id, out u) && u.Owner == CountryIndex) u.Reinforce = On;
            }
        }
    }
}
