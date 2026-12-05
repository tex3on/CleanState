using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>Everything a commander adds to the divisions of his army. Fractions (Fx): 100 = +10 %.</summary>
    public struct CommanderMods
    {
        public long Attack, Defense;     // added to the attack / defense channel
        public long OrgRecovery;         // x organization recovery
        public long Trench;              // x dig-in speed
        public long SupplyEfficiency;    // share of out-of-supply attrition that is cut
    }

    /// <summary>
    /// Commanders (generals): deterministic generation, lookup, modifiers and XP. Pure functions over Database/state.
    /// A commander leads an army group (CommanderState.AssignedArmy = ArmyGroup.Id); every division with UnitState.Group = that id
    /// gets his bonuses. Divisions outside any group, or in a group without a commander, get nothing.
    /// </summary>
    public static class Commanders
    {
        public static CommanderState Find(CountryState c, int id)
        {
            for (int i = 0; i < c.Commanders.Count; i++) if (c.Commanders[i].Id == id) return c.Commanders[i];
            return null;
        }

        /// <summary>The commander leading an army group of this country, or null.</summary>
        /// <summary>The most divisions an army led by this commander keeps (rules.commanderDivisionLimit by level).</summary>
        public static int DivisionLimit(Simulation sim, CommanderState m)
        {
            var l = sim.Db.Rules.CommanderDivisionLimit; int i = m.Level - 1; if (i < 0) i = 0; if (i >= l.Count) i = l.Count - 1;
            return l[i];
        }

        /// <summary>The Reserve army of a country (auto-created: no front, no general), or null.</summary>
        public static ArmyGroup ReserveOf(CountryState c) { foreach (var g in c.Groups) if (g.Reserve) return g; return null; }

        /// <summary>
        /// Command limit (batch item 13): an army with a general keeps at most DivisionLimit divisions; the surplus (the highest unit ids) moves to the country's Reserve army, which is
        /// created when needed. Nobody is deleted and nobody moves: the divisions keep their tile, only army and front assignment change (Direction 0). Only for human countries (the AI keeps
        /// its single army: the limit would only churn its orders). An army without a general has no limit. Returns the number of divisions moved (0 = nothing to do).
        /// </summary>
        public static int EnforceLimit(Simulation sim, int owner, int group)
        {
            var c = sim.State.Countries[owner];
            if (c.IsAI || group == 0) return 0;
            var g = DeleteGroupCommand.FindGroup(c, group); var m = OfArmy(c, group);
            if (g == null || m == null || g.Reserve) return 0;
            int limit = DivisionLimit(sim, m);
            var units = new List<UnitState>();
            foreach (var u in sim.State.Units) if (u.Owner == owner && u.Group == group) units.Add(u);
            if (units.Count <= limit) return 0;
            units.Sort((a, b) => a.Id.CompareTo(b.Id));
            var reserve = ReserveOf(c);
            if (reserve == null)
            {
                int id = 1; foreach (var x in c.Groups) if (x.Id >= id) id = x.Id + 1;
                reserve = new ArmyGroup { Id = id, Name = "Reserve", Reserve = true };
                c.Groups.Add(reserve);
            }
            int moved = 0;
            for (int i = limit; i < units.Count; i++) { units[i].Group = reserve.Id; units[i].Direction = 0; moved++; }
            sim.Emit(SimEventType.Message, owner, group, "reserve:" + reserve.Id + ":" + moved);
            sim.Cache.FrontsDirty = true;
            return moved;
        }

        public static CommanderState OfArmy(CountryState c, int groupId)
        {
            if (groupId == 0) return null;
            for (int i = 0; i < c.Commanders.Count; i++) if (c.Commanders[i].AssignedArmy == groupId) return c.Commanders[i];
            return null;
        }

        public static CommanderState LeaderOf(Simulation sim, UnitState u)
        {
            if (u.Group == 0 || u.Owner < 0 || u.Owner >= sim.State.Countries.Count) return null;
            return OfArmy(sim.State.Countries[u.Owner], u.Group);
        }

        /// <summary>Modifiers of a commander: a flat level bonus on attack/defense plus his traits, scaled by his level.</summary>
        public static CommanderMods ModsOf(Simulation sim, CommanderState cmd)
        {
            var m = new CommanderMods();
            if (cmd == null) return m;
            var r = sim.Db.Rules;
            long scale = Fx.One + Fx.FromDouble(r.CommanderTraitLevelScale) * (cmd.Level - 1);
            m.Attack = m.Defense = Fx.FromDouble(r.CommanderLevelBonus) * cmd.Level;
            foreach (var id in cmd.Traits)
            {
                TraitDef t;
                if (!sim.Db.TraitById.TryGetValue(id, out t)) continue;   // a trait removed by a data patch is ignored
                m.Attack += Fx.Mul(t.AttackFx, scale);
                m.Defense += Fx.Mul(t.DefenseFx, scale);
                m.OrgRecovery += Fx.Mul(t.OrgRecoveryFx, scale);
                m.Trench += Fx.Mul(t.TrenchFx, scale);
                m.SupplyEfficiency += Fx.Mul(t.SupplyEfficiencyFx, scale);
            }
            if (m.SupplyEfficiency > Fx.One) m.SupplyEfficiency = Fx.One;
            return m;
        }

        public static CommanderMods ModsFor(Simulation sim, UnitState u) { return ModsOf(sim, LeaderOf(sim, u)); }

        // ------------------------------------------------------------------ XP and levels

        public static void AddXp(Simulation sim, CommanderState cmd, long xp)
        {
            var r = sim.Db.Rules;
            cmd.Xp += xp;
            while (cmd.Level < r.CommanderMaxLevel && cmd.Level - 1 < r.CommanderXpLevels.Count && cmd.Xp >= Fx.FromDouble(r.CommanderXpLevels[cmd.Level - 1]))
            {
                cmd.Level++;
                // a more experienced commander can pick up one more trait (never more than the 2 slots)
                if (cmd.Level >= r.CommanderTraitLevel && cmd.Traits.Count < MaxTraits(cmd.Level)) AddRandomTrait(sim.Db, cmd, sim.State.Rng);
                sim.Emit(SimEventType.CommanderLevelUp, cmd.Owner, cmd.Id, cmd.Level.ToString());
            }
        }

        /// <summary>One battle day: every commander who leads at least one division on this side earns XP once.</summary>
        public static void GrantBattleXp(Simulation sim, List<UnitState> side)
        {
            long xp = Fx.FromDouble(sim.Db.Rules.CommanderXpPerBattleDay);
            if (xp <= 0) return;
            for (int i = 0; i < side.Count; i++)
            {
                var cmd = LeaderOf(sim, side[i]);
                if (cmd == null) continue;
                bool seen = false;   // side lists are short; a linear look back keeps this allocation-free
                for (int j = 0; j < i; j++) if (LeaderOf(sim, side[j]) == cmd) { seen = true; break; }
                if (!seen) AddXp(sim, cmd, xp);
            }
        }

        /// <summary>Trait slots: 1 at levels 1-2, 2 from level 3 (the data rule `commanderTraitLevel` decides when the second is learned).</summary>
        public static int MaxTraits(int level) { return level >= 3 ? 2 : 1; }

        // ------------------------------------------------------------------ generation

        /// <summary>
        /// Creates the starting commanders of every living country. Uses its own generator seeded from the scenario seed and the
        /// country index, so it never touches State.Rng (the rest of the game is identical with or without it).
        /// Count = commanderBaseCount + (regions owned) / commanderRegionsPerExtra.
        /// </summary>
        public static void Generate(Database db, GameState s, ulong scenarioSeed)
        {
            var r = db.Rules;
            foreach (var c in s.Countries)
            {
                c.Commanders.Clear(); c.NextCommanderId = 1;
                if (!c.Alive) continue;
                int regions = 0; foreach (var rg in s.Regions) if (rg.Owner == c.Index) regions++;
                int count = r.CommanderBaseCount + regions / (r.CommanderRegionsPerExtra < 1 ? 1 : r.CommanderRegionsPerExtra);
                var rng = new DeterministicRandom((scenarioSeed ^ 0xC0DEC0DEUL) + (ulong)(c.Index + 1) * 0x9E3779B97F4A7C15UL);
                for (int k = 0; k < 4; k++) rng.NextULong();   // warm-up: neighbouring seeds start correlated
                var usedNames = new HashSet<int>();
                for (int i = 0; i < count; i++)
                {
                    var cmd = new CommanderState { Id = c.NextCommanderId++, Owner = c.Index };
                    // level 1 60 %, 2 25 %, 3 12 %, 4 3 %
                    int roll = rng.Range(0, 100);
                    cmd.Level = roll < 60 ? 1 : roll < 85 ? 2 : roll < 97 ? 3 : 4;
                    if (cmd.Level > r.CommanderMaxLevel) cmd.Level = r.CommanderMaxLevel;
                    cmd.Xp = cmd.Level > 1 && cmd.Level - 2 < r.CommanderXpLevels.Count ? Fx.FromDouble(r.CommanderXpLevels[cmd.Level - 2]) : 0;
                    int traits = rng.Range(0, MaxTraits(cmd.Level) + 1);
                    for (int t = 0; t < traits; t++) AddRandomTrait(db, cmd, rng);
                    cmd.Name = PickName(db, rng, usedNames, cmd.Id);
                    c.Commanders.Add(cmd);
                }
            }
        }

        static void AddRandomTrait(Database db, CommanderState cmd, DeterministicRandom rng)
        {
            var free = new List<string>();
            foreach (var t in db.Traits) if (!cmd.Traits.Contains(t.Id)) free.Add(t.Id);
            if (free.Count == 0) return;
            cmd.Traits.Add(free[rng.Range(0, free.Count)]);
        }

        static string PickName(Database db, DeterministicRandom rng, HashSet<int> used, int number)
        {
            var pool = db.CommanderNames;
            if (pool == null || pool.Count == 0 || used.Count >= pool.Count) return "Commander " + number;
            int idx;
            do { idx = rng.Range(0, pool.Count); } while (!used.Add(idx));
            return pool[idx];
        }

        // ------------------------------------------------------------------ AI helper

        /// <summary>Best commander without an army: highest level, then most XP, then lowest Id. Null when none is free.</summary>
        public static CommanderState BestFree(CountryState c)
        {
            CommanderState best = null;
            foreach (var cmd in c.Commanders)
            {
                if (cmd.AssignedArmy != 0) continue;
                if (best == null || cmd.Level > best.Level || (cmd.Level == best.Level && cmd.Xp > best.Xp)) best = cmd;
            }
            return best;
        }
    }
}
