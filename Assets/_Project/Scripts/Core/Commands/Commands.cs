using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Every player/AI action is a command. The UI never edits GameState directly.
    /// This is what makes multiplayer (send commands, not state), replays and undo-free debugging possible.
    /// Validate returns null when OK, or a short reason (shown in the UI).
    /// </summary>
    public interface ICommand
    {
        int Country { get; }
        string Validate(Simulation sim);
        void Execute(Simulation sim);
    }

    public abstract class CommandBase : ICommand
    {
        public int CountryIndex;
        public int Country { get { return CountryIndex; } }
        public abstract string Validate(Simulation sim);
        public abstract void Execute(Simulation sim);
        protected CountryState C(Simulation sim) { return sim.State.Countries[CountryIndex]; }
    }

    public sealed class MoveUnitsCommand : CommandBase
    {
        public List<int> UnitIds = new List<int>();
        public int TargetTile;

        public override string Validate(Simulation sim)
        {
            if (TargetTile < 0 || TargetTile >= sim.State.Tiles.Length) return "bad_tile";
            // divisions in training cannot be ordered away (cancel the training first); if every selected division trains, say so
            // a retreating division (Retreat.cs) takes no other orders: it may not be redirected, least of all onto hostile ground
            int own = 0, training = 0, retreating = 0;
            foreach (int id in UnitIds) { UnitState tu; if (sim.Cache.UnitById.TryGetValue(id, out tu) && tu.Owner == CountryIndex) { own++; if (tu.TrainingDays > 0) training++; else if (tu.Retreating) retreating++; } }
            if (own > 0 && training == own) return "training";
            if (own > 0 && training + retreating == own) return "retreating";
            bool open = sim.CanEnter(CountryIndex, TargetTile);
            // Closed target (foreign land, no war/alliance; water): the division walks to the border, so at least one must have a first step.
            // Open target: the path is cut at the first enemy tile the advance rule (Advance.cs) refuses to capture; at least one division must be able to take
            // a step, otherwise the order fails with the reason (advance_not_adjacent / advance_not_connected / advance_too_deep).
            bool anyPath = false, cooling = false; string advanceError = null;
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != CountryIndex || u.TrainingDays > 0 || u.Retreating) continue;
                if (u.Tile == TargetTile) return null;
                var path = PathFor(sim, u, open);
                if (path == null) continue;
                if (u.RetreatCooldown > 0 && WalksIntoHostile(sim, path)) { cooling = true; continue; }
                anyPath = true;
                string err; var legal = Advance.LegalPrefix(sim, CountryIndex, path, out err);
                if (legal.Count > 0) return null;
                if (advanceError == null) advanceError = err;
            }
            if (anyPath) return advanceError ?? "no_access";
            if (cooling) return "retreat_cooldown";
            return open ? null : "no_access";
        }

        /// <summary>Right after a retreat a division may not walk into hostile land (Retreat.cs).</summary>
        bool WalksIntoHostile(Simulation sim, List<int> path)
        {
            foreach (int t in path) if (Retreat.IsHostileTile(sim, CountryIndex, t)) return true;
            return false;
        }

        /// <summary>Enterable target: normal path (if unreachable by open ground, go as far as possible); closed target: stop before the border.</summary>
        List<int> PathFor(Simulation sim, UnitState u, bool open)
        {
            var path = open ? sim.Paths.FindPath(CountryIndex, u.Tile, TargetTile) : null;
            return path ?? sim.Paths.FindPathToward(CountryIndex, u.Tile, TargetTile);
        }

        public override void Execute(Simulation sim)
        {
            bool open = sim.CanEnter(CountryIndex, TargetTile);
            foreach (int id in UnitIds)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(id, out u) || u.Owner != CountryIndex) continue;
                if (u.TrainingDays > 0 || u.Retreating) continue;
                var path = PathFor(sim, u, open);
                if (path == null) continue;
                if (u.RetreatCooldown > 0 && WalksIntoHostile(sim, path)) continue;
                string advErr; path = Advance.LegalPrefix(sim, CountryIndex, path, out advErr);   // stops in front of the first refused capture
                if (path.Count == 0 && advErr != null) continue;                                  // nothing allowed for this division: it keeps its old order
                // leaving a battle you started cancels your part in it
                if (u.BattleId != 0)
                {
                    foreach (var b in sim.State.Battles) if (b.Id == u.BattleId) b.Attackers.Remove(u.Id);
                    u.BattleId = 0;
                }
                u.Path = path;
                u.MoveProgress = 0;
                u.Pinned = true; u.Direction = 0;   // manual orders: the front auto-distribution leaves it alone until released
            }
        }
    }

    public sealed class BuildCommand : CommandBase
    {
        public int Region;
        public string Building;

        public override string Validate(Simulation sim)
        {
            BuildingDef b;
            if (!sim.Db.BuildingById.TryGetValue(Building, out b)) return "unknown_building";
            if (Region < 0 || Region >= sim.State.Regions.Count) return "bad_region";
            var r = sim.State.Regions[Region];
            var c = C(sim);
            if (r.Owner != CountryIndex || r.Controller != CountryIndex) return "not_your_region";
            if (!b.Unlocked && !c.UnlockedBuildings.Contains(b.Id)) return "locked";
            if (b.RequiredEra > c.Era) return "era_required";
            if (!string.IsNullOrEmpty(b.RequiredTech) && !c.Techs.Contains(b.RequiredTech)) return "tech_required";
            int queued = 0;
            foreach (var it in c.Construction) if (it.Region == Region && it.Building == Building) queued++;
            if (r.BuildingCount(Building) + queued >= b.MaxPerRegion) return "region_full";
            if (c.Money < Logistics.BuildMoney(b, r.BuildingCount(Building) + queued)) return "no_money";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            var c = C(sim); var b = sim.Db.BuildingById[Building];
            int existing = sim.State.Regions[Region].BuildingCount(Building);
            foreach (var it in c.Construction) if (it.Region == Region && it.Building == Building) existing++;
            c.Money -= Logistics.BuildMoney(b, existing);
            c.Construction.Add(new ConstructionItem { Building = Building, Region = Region, Cost = Logistics.BuildPoints(b, existing) });
        }
    }

    /// <summary>Orders a division of a template: manpower, money and strategic resources are paid now, production points over time.</summary>
    public sealed class RecruitCommand : CommandBase
    {
        public int Region;
        public int Template;

        public override string Validate(Simulation sim)
        {
            var c = C(sim);
            var t = Divisions.Find(c, Template);
            if (t == null) return "unknown_template";
            string bad = Divisions.Validate(sim, c, t.Battalions, t.Support);
            if (bad != null) return bad;
            var st = sim.Cache.Stats(CountryIndex, Template, null);
            if (c.Manpower < st.Manpower) return "no_manpower";
            if (c.Money < st.CostMoney) return "no_money";
            foreach (var kv in st.Resources)
            {
                long have; c.ResourceStock.TryGetValue(kv.Key, out have);
                if (have < kv.Value) return "no_" + kv.Key;
            }
            if (Region < 0 || Region >= sim.State.Regions.Count || sim.State.Regions[Region].Controller != CountryIndex) return "not_your_region";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            var c = C(sim);
            var st = sim.Cache.Stats(CountryIndex, Template, null);
            c.Manpower -= st.Manpower;
            c.Money -= st.CostMoney;
            foreach (var kv in st.Resources) c.ResourceStock[kv.Key] = c.ResourceStock[kv.Key] - kv.Value;
            c.Recruitment.Add(new RecruitItem { Template = Template, Region = Region });
        }

        public static bool UnitAvailable(Simulation sim, CountryState c, UnitDef u)
        {
            if (u.Era > c.Era) return false;
            if (!u.Unlocked && !c.UnlockedUnits.Contains(u.Id)) return false;
            if (!string.IsNullOrEmpty(u.RequiredTech) && !c.Techs.Contains(u.RequiredTech)) return false;
            return true;
        }
    }

    public sealed class StartResearchCommand : CommandBase
    {
        public string Tech;

        public override string Validate(Simulation sim)
        {
            TechDef t;
            if (!sim.Db.TechById.TryGetValue(Tech, out t)) return "unknown_tech";
            var c = C(sim);
            if (!ResearchSystem.CanResearch(sim, c, t)) return "not_available";
            int used = 0;
            foreach (var s in c.Research) if (s.Tech != null) used++;
            if (used >= c.ResearchSlots) return "no_free_slot";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            var c = C(sim);
            while (c.Research.Count < c.ResearchSlots) c.Research.Add(new ResearchSlot());
            foreach (var s in c.Research) if (s.Tech == null) { s.Tech = Tech; s.Progress = 0; return; }
        }
    }

    public sealed class StartFocusCommand : CommandBase
    {
        public string Focus;

        public override string Validate(Simulation sim)
        {
            FocusDef f;
            if (!sim.Db.FocusById.TryGetValue(Focus, out f)) return "unknown_focus";
            return FocusSystem.CanTake(sim, C(sim), f) ? null : "not_available";
        }

        public override void Execute(Simulation sim)
        {
            var c = C(sim);
            c.CurrentFocus = Focus;
            c.FocusDaysLeft = sim.Db.FocusById[Focus].Days;
        }
    }

    public sealed class SetLawCommand : CommandBase
    {
        public string Law;

        public override string Validate(Simulation sim)
        {
            LawDef l;
            if (!sim.Db.LawById.TryGetValue(Law, out l)) return "unknown_law";
            var c = C(sim);
            string cur;
            if (c.Laws.TryGetValue(l.Group, out cur) && cur == Law) return "already_active";
            if (c.PoliticalPower < l.PoliticalPowerCostFx) return "no_political_power";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            var c = C(sim); var l = sim.Db.LawById[Law];
            string cur; LawDef old;
            if (c.Laws.TryGetValue(l.Group, out cur) && sim.Db.LawById.TryGetValue(cur, out old))
                foreach (var e in old.Effects) Effects.Revert(c, e);
            c.PoliticalPower -= l.PoliticalPowerCostFx;
            c.Laws[l.Group] = l.Id;
            sim.ApplyEffects(c, l.Effects);
        }
    }

    public sealed class DeclareWarCommand : CommandBase
    {
        public int Target;
        /// <summary>Debug only: why this war was declared ("player", "ai:border_tension ..."). Not part of GameState, never read by the rules.</summary>
        public string Reason;
        /// <summary>War goal: region indexes of the target the declarer wants (set by the AI war evaluation, empty for a human). Stored in WarState.Goals.</summary>
        public List<int> Goals;

        public override string Validate(Simulation sim)
        {
            var c = C(sim); var t = sim.Country(Target);
            if (t == null || !t.Alive || Target == CountryIndex) return "bad_target";
            if (sim.AtWar(CountryIndex, Target)) return "already_at_war";
            if (sim.Allied(CountryIndex, Target)) return "allied";
            if (c.CannotDeclareWar) return "treaty_forbids_war";
            IdeologyDef ide;
            bool free = sim.Db.IdeologyById.TryGetValue(c.Ideology, out ide) && ide.FreeWarDeclaration;
            if (!free && c.PoliticalPower < Fx.FromDouble(sim.Db.Rules.DeclareWarPoliticalPower)) return "no_political_power";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            var c = C(sim);
            IdeologyDef ide;
            bool free = sim.Db.IdeologyById.TryGetValue(c.Ideology, out ide) && ide.FreeWarDeclaration;
            if (!free) c.PoliticalPower -= Fx.FromDouble(sim.Db.Rules.DeclareWarPoliticalPower);

            var war = new WarState { Id = sim.State.NextWarId++, Started = sim.State.Date, StartTick = sim.State.Tick, Declarer = CountryIndex, Target = Target };
            if (Goals != null) war.Goals.AddRange(Goals);
            war.Attackers.Add(CountryIndex);
            war.Defenders.Add(Target);
            c.LastWarDeclaredTick = sim.State.Tick;
            // allies that border an enemy join at once, the others wait (WarCoalitions)
            WarCoalitions.Recruit(sim, war);
            sim.State.Wars.Add(war);
            sim.Cache.FrontsDirty = true;
            sim.AddRelation(CountryIndex, Target, -50);
            sim.Emit(SimEventType.WarDeclared, CountryIndex, Target, Reason);
            // Allies pulled into the war get their own event, so the UI can log it and auto-pause when the player is one of them or a target
            // ("joined:<tag>" in the text; not a new war). Before this the player saw one declaration and then enemy armies from nowhere.
            foreach (int m in war.Attackers) if (m != CountryIndex) sim.Emit(SimEventType.WarDeclared, m, Target, "joined:" + c.Tag);
            foreach (int m in war.Defenders) if (m != Target) sim.Emit(SimEventType.WarDeclared, CountryIndex, m, "joined:" + sim.State.Countries[Target].Tag);
            sim.Debug("war#" + war.Id + " " + c.Tag + " -> " + sim.State.Countries[Target].Tag + " reason=" + (Reason ?? "unspecified")
                + " | attackers " + TagList(sim, war.Attackers) + " | defenders " + TagList(sim, war.Defenders)
                + (war.PendingAttackers.Count + war.PendingDefenders.Count > 0 ? " | pending " + TagList(sim, war.PendingAttackers) + " / " + TagList(sim, war.PendingDefenders) : "")
                + (war.Goals.Count > 0 ? " | goals " + GoalList(sim, war.Goals) : ""));
        }

        static string GoalList(Simulation sim, List<int> l)
        {
            var parts = new List<string>();
            foreach (int i in l) parts.Add(sim.State.Regions[i].Id);
            return string.Join(",", parts);
        }

        static string TagList(Simulation sim, List<int> l)
        {
            var parts = new List<string>();
            foreach (int i in l) parts.Add(sim.State.Countries[i].Tag);
            return string.Join(",", parts);
        }
    }

    /// <summary>Proposes white peace. AI targets accept if the war goes badly for them or has lasted over a year.</summary>
    public sealed class ProposePeaceCommand : CommandBase
    {
        public int Target;

        public override string Validate(Simulation sim)
        {
            if (!sim.AtWar(CountryIndex, Target)) return "not_at_war";
            var t = sim.State.Countries[Target];
            if (t.IsAI && !AISystem.WouldAcceptPeace(sim, Target, CountryIndex)) return "refused";
            return null;
        }

        public override void Execute(Simulation sim) { DiplomacySystem.WhitePeace(sim, CountryIndex, Target); }
    }

    public sealed class AdvanceEraCommand : CommandBase
    {
        public override string Validate(Simulation sim)
        {
            var c = C(sim);
            if (c.Era + 1 >= sim.Db.Eras.Count) return "last_era";
            var next = sim.Db.Eras[c.Era + 1];
            int techs = 0;
            foreach (var id in c.Techs) { TechDef t; if (sim.Db.TechById.TryGetValue(id, out t) && t.Era == c.Era) techs++; }
            if (techs < next.RequiredTechsOfPreviousEra) return "need_techs";
            if (c.Money < next.AdvanceMoneyFx) return "no_money";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            var c = C(sim);
            var next = sim.Db.Eras[c.Era + 1];
            c.Money -= next.AdvanceMoneyFx;
            c.Era++;
            sim.ApplyEffects(c, next.Effects);
            sim.Emit(SimEventType.EraAdvanced, c.Index, c.Era, next.Id);
        }
    }

    public sealed class FormAllianceCommand : CommandBase
    {
        public int Target;

        public override string Validate(Simulation sim)
        {
            if (sim.Allied(CountryIndex, Target) || sim.AtWar(CountryIndex, Target)) return "not_possible";
            if (sim.Relation(CountryIndex, Target) < 50) return "relations_too_low";
            return null;
        }

        public override void Execute(Simulation sim)
        {
            Cycles.OnAlliance(sim, CountryIndex, Target);
            foreach (var al in sim.State.Alliances)
                if (al.Contains(CountryIndex)) { if (!al.Contains(Target)) al.Add(Target); return; }
            sim.State.Alliances.Add(new List<int> { CountryIndex, Target });
        }
    }

    public sealed class ImproveRelationsCommand : CommandBase
    {
        public int Target;
        public override string Validate(Simulation sim)
        {
            if (C(sim).PoliticalPower < 25 * Fx.One) return "no_political_power";
            return Target == CountryIndex || sim.Country(Target) == null ? "bad_target" : null;
        }
        public override void Execute(Simulation sim) { C(sim).PoliticalPower -= 25 * Fx.One; sim.AddRelation(CountryIndex, Target, 15); }
    }
}
