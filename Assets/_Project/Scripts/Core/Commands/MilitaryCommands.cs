using System.Collections.Generic;

namespace GS.Core
{
    // ==========================================================================================
    //  Commands for divisions, army groups, fronts and region links (O1 + O4).
    //  Every one validates ownership first: a command may only touch the issuing country's own things.
    // ==========================================================================================

    /// <summary>Creates a division template (TemplateId = 0) or edits an existing one (all its divisions update).</summary>
    public sealed class SaveTemplateCommand : CommandBase
    {
        public int TemplateId;
        public string Name;
        public List<string> Battalions = new List<string>();
        public List<string> Support = new List<string>();

        public override string Validate(Simulation sim)
        {
            var c = C(sim);
            if (string.IsNullOrEmpty(Name) || Name.Length > 40) return "bad_name";
            if (TemplateId != 0 && Divisions.Find(c, TemplateId) == null) return "unknown_template";
            return Divisions.Validate(sim, c, Battalions, Support);
        }

        public override void Execute(Simulation sim)
        {
            var c = C(sim);
            if (TemplateId == 0) Divisions.AddTemplate(sim, c, Name, Battalions, Support, false);
            else
            {
                var t = Divisions.Find(c, TemplateId);
                t.Name = Name; t.Battalions = new List<string>(Battalions); t.Support = new List<string>(Support); t.Auto = false;
            }
            sim.Cache.InvalidateStats();
            // divisions of an edited template may exceed the new max strength / organization
            foreach (var u in sim.State.Units)
            {
                if (u.Owner != CountryIndex || u.TemplateId != TemplateId) continue;
                var st = sim.Cache.Stats(u.Owner, u.TemplateId, null);
                if (u.Strength > st.MaxStrength) u.Strength = st.MaxStrength;
                if (u.Organization > st.MaxOrganization) u.Organization = st.MaxOrganization;
            }
        }
    }

    public sealed class DeleteTemplateCommand : CommandBase
    {
        public int TemplateId;

        public override string Validate(Simulation sim)
        {
            var c = C(sim);
            if (Divisions.Find(c, TemplateId) == null) return "unknown_template";
            foreach (var u in sim.State.Units) if (u.Owner == CountryIndex && u.TemplateId == TemplateId) return "template_in_use";
            foreach (var it in c.Recruitment) if (it.Template == TemplateId) return "template_in_use";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            var c = C(sim);
            c.Templates.Remove(Divisions.Find(c, TemplateId));
            sim.Cache.InvalidateStats();
        }
    }

    public sealed class CreateGroupCommand : CommandBase
    {
        public string Name;
        public override string Validate(Simulation sim) { return string.IsNullOrEmpty(Name) || Name.Length > 40 ? "bad_name" : null; }
        public override void Execute(Simulation sim) { var c = C(sim); c.Groups.Add(new ArmyGroup { Id = c.NextGroupId++, Name = Name }); }
    }

    public sealed class DeleteGroupCommand : CommandBase
    {
        public int GroupId;
        public override string Validate(Simulation sim) { return FindGroup(C(sim), GroupId) == null ? "unknown_group" : null; }
        public override void Execute(Simulation sim)
        {
            var c = C(sim);
            c.Groups.Remove(FindGroup(c, GroupId));
            foreach (var u in sim.State.Units) if (u.Owner == CountryIndex && u.Group == GroupId) u.Group = 0;
            foreach (var cmd in c.Commanders) if (cmd.AssignedArmy == GroupId) cmd.AssignedArmy = 0;   // the army is gone, its commander is free again
            foreach (var f in sim.State.Fronts) if (f.Owner == CountryIndex && f.Group == GroupId) f.Group = 0;
            foreach (var f in sim.State.Fronts) if (f.Owner == CountryIndex) foreach (var d in f.Directions) if (d.Group == GroupId) d.Group = 0;
        }
        public static ArmyGroup FindGroup(CountryState c, int id) { foreach (var g in c.Groups) if (g.Id == id) return g; return null; }
    }

    /// <summary>Puts divisions into an army group (GroupId 0 = remove from any group).</summary>
    public sealed class AssignGroupCommand : CommandBase
    {
        public int GroupId;
        public List<int> UnitIds = new List<int>();
        public override string Validate(Simulation sim) { return GroupId != 0 && DeleteGroupCommand.FindGroup(C(sim), GroupId) == null ? "unknown_group" : null; }
        public override void Execute(Simulation sim)
        {
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (sim.Cache.UnitById.TryGetValue(id, out u) && u.Owner == CountryIndex) u.Group = GroupId;
            }
            Commanders.EnforceLimit(sim, CountryIndex, GroupId);   // an army with a general never grows past its command limit
        }
    }

    /// <summary>Gives a front to an army group (0 = all free divisions).</summary>
    public sealed class SetFrontGroupCommand : CommandBase
    {
        public int Front, GroupId;
        public override string Validate(Simulation sim)
        {
            var f = FrontSystem.FrontById(sim, Front);
            if (f == null || f.Owner != CountryIndex) return "unknown_front";
            return GroupId != 0 && DeleteGroupCommand.FindGroup(C(sim), GroupId) == null ? "unknown_group" : null;
        }
        public override void Execute(Simulation sim) { var f = FrontSystem.FrontById(sim, Front); f.Group = GroupId; foreach (var d in f.Directions) d.Group = 0; }   // giving the whole front away also resets the armies of single stretches
    }

    /// <summary>Draws a direction: a segment of your border hexes + the enemy region it pushes toward.</summary>
    public sealed class CreateDirectionCommand : CommandBase
    {
        public int Front;
        public List<int> Tiles = new List<int>();
        public int TargetRegion = -1;
        public string Name;
        public int Mode;

        public override string Validate(Simulation sim)
        {
            var f = FrontSystem.FrontById(sim, Front);
            if (f == null || f.Owner != CountryIndex) return "unknown_front";
            if (Tiles.Count == 0) return "no_tiles";
            FrontSystem.EnsureFresh(sim);
            HashSet<int> border;
            if (!sim.Cache.BorderOf.TryGetValue(f.Id, out border)) return "no_border";
            foreach (int t in Tiles) if (!border.Contains(t)) return "not_border";
            if (TargetRegion < 0 || TargetRegion >= sim.State.Regions.Count) return "bad_region";
            if (Mode < 0 || Mode > 1) return "bad_mode";
            if (Mode == 1 && !sim.AtWar(f.Owner, f.Enemy)) return "attack_in_peace";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            var f = FrontSystem.FrontById(sim, Front);
            // a hex belongs to one direction only: the new one takes over
            foreach (var d in f.Directions) d.Tiles.RemoveAll(t => Tiles.Contains(t));
            for (int i = f.Directions.Count - 1; i >= 0; i--) if (f.Directions[i].Tiles.Count == 0) f.Directions.RemoveAt(i);
            f.Directions.Add(new DirectionState
            {
                Id = sim.State.NextDirectionId++, Name = Name ?? "", Tiles = new List<int>(Tiles), TargetRegion = TargetRegion, Mode = Mode
            });
        }
    }

    public sealed class RemoveDirectionCommand : CommandBase
    {
        public int Direction;
        public override string Validate(Simulation sim)
        {
            FrontState f; var d = FrontSystem.DirectionById(sim, Direction, out f);
            return d == null || f.Owner != CountryIndex ? "unknown_direction" : null;
        }
        public override void Execute(Simulation sim)
        {
            FrontState f; var d = FrontSystem.DirectionById(sim, Direction, out f);
            f.Directions.Remove(d);
            foreach (var u in sim.State.Units) if (u.Direction == Direction) u.Direction = 0;
        }
    }

    public sealed class SetDirectionModeCommand : CommandBase
    {
        public int Direction, Mode;
        public override string Validate(Simulation sim)
        {
            FrontState f; var d = FrontSystem.DirectionById(sim, Direction, out f);
            if (d == null || f.Owner != CountryIndex) return "unknown_direction";
            if (Mode == 1 && !sim.AtWar(f.Owner, f.Enemy)) return "attack_in_peace";
            return Mode < 0 || Mode > 1 ? "bad_mode" : null;
        }
        public override void Execute(Simulation sim) { FrontState f; FrontSystem.DirectionById(sim, Direction, out f).Mode = Mode; }
    }

    /// <summary>Marks (or unmarks) the main operation. Needs enough width AND enough enemy divisions; one per front.</summary>
    public sealed class SetMainOperationCommand : CommandBase
    {
        public int Direction;
        public bool Main = true;
        public override string Validate(Simulation sim)
        {
            FrontState f; var d = FrontSystem.DirectionById(sim, Direction, out f);
            if (d == null || f.Owner != CountryIndex) return "unknown_direction";
            return Main ? FrontSystem.CanBeMain(sim, f, d) : null;
        }
        public override void Execute(Simulation sim) { FrontState f; FrontSystem.DirectionById(sim, Direction, out f).Main = Main; }
    }

    /// <summary>Fills a front with directions automatically (chunks of its border segments).</summary>
    public sealed class AutoDirectionsCommand : CommandBase
    {
        public int Front;
        public override string Validate(Simulation sim)
        {
            var f = FrontSystem.FrontById(sim, Front);
            return f == null || f.Owner != CountryIndex ? "unknown_front" : null;
        }
        public override void Execute(Simulation sim) { FrontSystem.AutoDirections(sim, FrontSystem.FrontById(sim, Front)); }
    }

    /// <summary>Manual correction of the auto-distribution: pins divisions to a direction (they still get auto orders there).</summary>
    public sealed class AssignToDirectionCommand : CommandBase
    {
        public int Direction;
        public List<int> UnitIds = new List<int>();
        public override string Validate(Simulation sim)
        {
            FrontState f; var d = FrontSystem.DirectionById(sim, Direction, out f);
            return d == null || f.Owner != CountryIndex ? "unknown_direction" : null;
        }
        public override void Execute(Simulation sim)
        {
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (sim.Cache.UnitById.TryGetValue(id, out u) && u.Owner == CountryIndex) { u.Direction = Direction; u.Pinned = true; }
            }
        }
    }

    /// <summary>Gives divisions back to the auto-distribution.</summary>
    public sealed class ReleaseUnitsCommand : CommandBase
    {
        public List<int> UnitIds = new List<int>();
        public override string Validate(Simulation sim) { return null; }
        public override void Execute(Simulation sim)
        {
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (sim.Cache.UnitById.TryGetValue(id, out u) && u.Owner == CountryIndex) { u.Pinned = false; u.Direction = 0; }
            }
        }
    }

    /// <summary>Builds the next road (Kind 1) or rail (Kind 2) level between two adjacent regions you control. Takes LinkBuildDays.</summary>
    public sealed class UpgradeLinkCommand : CommandBase
    {
        public int RegionA, RegionB;
        public int Kind = 1;

        public override string Validate(Simulation sim)
        {
            var rules = sim.Db.Rules;
            var l = sim.Cache.LinkOf(RegionA, RegionB);
            if (l == null) return "no_link";
            if (l.Upgrading != 0) return "already_building";
            var A = sim.State.Regions[l.A]; var B = sim.State.Regions[l.B];
            if (A.Controller != CountryIndex || B.Controller != CountryIndex) return "not_your_region";
            if (Kind == 1) { if (l.Road >= rules.MaxRoadLevel) return "max_level"; }
            else if (Kind == 2) { if (l.Rail >= rules.MaxRailLevel) return "max_level"; if (l.Road < 2) return "need_road"; }
            else return "bad_kind";
            return C(sim).Money < Cost(sim) ? "no_money" : null;
        }

        long Cost(Simulation sim) { return Fx.FromDouble(Kind == 1 ? sim.Db.Rules.RoadCostMoney : sim.Db.Rules.RailCostMoney); }

        public override void Execute(Simulation sim)
        {
            var l = sim.Cache.LinkOf(RegionA, RegionB);
            C(sim).Money -= Cost(sim);
            l.Upgrading = Kind; l.DaysLeft = sim.Db.Rules.LinkBuildDays;
        }
    }
}
