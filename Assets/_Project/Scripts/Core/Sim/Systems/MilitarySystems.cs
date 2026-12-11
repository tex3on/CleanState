using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// HoI4-style supply: flows from the capital and supply-hub regions through hexes you (or allies) control,
    /// up to a range in hexes. Units out of supply lose organization and strength.
    /// </summary>
    public sealed class SupplySystem : ISimSystem
    {
        readonly Queue<int> queue = new Queue<int>();
        int[] dist;

        public void Tick(Simulation sim)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            // Recomputed every day: it is cheap (BFS) and keeps saves deterministic (nothing cached outside GameState).
            Recompute(sim);

            long orgLoss = Fx.FromDouble(rules.OutOfSupplyOrgLossPerDay), strLoss = Fx.FromDouble(rules.OutOfSupplyStrengthLossPerDay);
            long orgGain = Fx.FromDouble(rules.OrgRecoveryPerDay), strGain = Fx.FromDouble(rules.StrengthRecoveryPerDay);
            for (int i = s.Units.Count - 1; i >= 0; i--)
            {
                var u = s.Units[i];
                var st = Divisions.StatsOf(sim, u);
                var cm = Commanders.ModsFor(sim, u);   // zero for divisions outside an army or without a commander
                u.Supplied = sim.Cache.IsSupplied(u.Owner, u.Tile) || AdjacentSupplied(sim, u.Owner, u.Tile);
                u.UnsuppliedDays = u.Supplied ? 0 : u.UnsuppliedDays + 1;
                bool fighting = u.BattleId != 0 || CombatSystem.IsDefending(sim, u);
                if (!u.Supplied)
                {
                    long keep = Fx.One - cm.SupplyEfficiency;   // logistician: less attrition out of supply
                    u.Organization -= Fx.Mul(orgLoss, keep); if (u.Organization < 0) u.Organization = 0;
                    u.Strength -= Fx.Mul(strLoss, keep);
                    if (u.Strength <= 0) { sim.LoseUnit(u, -1); continue; }
                }
                else if (!fighting && u.Path.Count == 0)
                {
                    long og = Fx.Mul(orgGain, Fx.One + cm.OrgRecovery); if (og < 0) og = 0;
                    u.Organization = u.Organization + og > st.MaxOrganization ? st.MaxOrganization : u.Organization + og;
                    u.Strength = u.Strength + strGain > st.MaxStrength ? st.MaxStrength : u.Strength + strGain;
                }

                // soft stack limit: every division above the tile's limit costs organization each day
                int over = sim.Cache.UnitsAt(u.Tile).Count - sim.StackSoft(u.Tile);
                if (over > 0 && u.Owner >= 0)
                {
                    u.Organization -= Fx.FromDouble(rules.StackOrgLossPerDay) * over; if (u.Organization < 0) u.Organization = 0;
                }

                // trenches: standing still builds them, moving wipes them (channel "trench")
                if (u.Path.Count > 0) u.Trench = 0;
                else if (u.BattleId == 0)
                {
                    long gain = Fx.Mul(Fx.Mul(Fx.FromDouble(rules.TrenchPerDay), st.TrenchRate), Fx.One + sim.State.Countries[u.Owner].Mod(Modifiers.TrenchFactor));
                    gain = Fx.Mul(gain, Fx.One + cm.Trench); if (gain < 0) gain = 0;
                    u.Trench = Fx.Clamp(u.Trench + gain, 0, Fx.FromDouble(rules.TrenchMax));
                }
            }
        }

        static bool AdjacentSupplied(Simulation sim, int country, int tile)
        {
            for (int d = 0; d < TileGraph.MaxDegree; d++)
            {
                int nb = sim.Graph.Neighbor(tile, d);
                if (nb >= 0 && sim.Cache.IsSupplied(country, nb)) return true;
            }
            return false;
        }

        /// <summary>
        /// A shielded oblast/ring hex of an enemy big city that holds one of our divisions counts as ours for supply
        /// (otherwise you could never supply an army marching past an intact city).
        /// </summary>
        static bool Pocket(Simulation sim, int country, int tile, int ctrl)
        {
            if (ctrl < 0 || !sim.AtWar(country, ctrl)) return false;
            int ri = sim.State.Tiles[tile].Region;
            if (ri < 0) return false;
            var r = sim.State.Regions[ri];
            if (!r.BigCity || r.CityTile < 0 || tile == r.CityTile || sim.State.Tiles[r.CityTile].Controller != ctrl) return false;
            foreach (var u in sim.Cache.UnitsAt(tile)) if ((u.Owner == country || sim.Allied(country, u.Owner)) && !u.Retreating) return true;   // a retreating division supplies nothing
            return false;
        }

        /// <summary>Fills the derived supply map now (see Simulation.EnsureSupplyMap).</summary>
        public static void ComputeMap(Simulation sim) { new SupplySystem().Recompute(sim); }

        void Recompute(Simulation sim)
        {
            var s = sim.State; var db = sim.Db;
            int tiles = s.Tiles.Length;
            if (sim.Cache.SuppliedFor == null || sim.Cache.SuppliedFor.Length != s.Countries.Count * tiles)
                sim.Cache.SuppliedFor = new bool[s.Countries.Count * tiles];
            if (dist == null || dist.Length != tiles) dist = new int[tiles];

            foreach (var c in s.Countries)
            {
                int offset = c.Index * tiles;
                for (int t = 0; t < tiles; t++) { sim.Cache.SuppliedFor[offset + t] = false; dist[t] = int.MaxValue; }
                if (!c.Alive) continue;
                queue.Clear();
                int bonus = (int)(c.Mod(Modifiers.SupplyRange) / Fx.One);   // range is counted in standard steps; the BFS below works in thousandths

                // sources: capital (big range) and regions with a supply hub (smaller range), both must be controlled
                for (int ri = 0; ri < s.Regions.Count; ri++)
                {
                    var r = s.Regions[ri];
                    if (r.Controller != c.Index || r.CityTile < 0) continue;
                    int range = -1;
                    if (ri == c.CapitalRegion) range = db.Rules.SupplyRangeHexes + bonus;
                    else
                        foreach (var kv in r.Buildings)
                        {
                            BuildingDef b;
                            if (kv.Value > 0 && db.BuildingById.TryGetValue(kv.Key, out b) && b.SupplyHub) { range = db.Rules.SupplyHubRangeHexes + bonus; break; }
                        }
                    if (range < 0) continue;
                    // store "remaining range" negated in dist so the best source wins
                    int start = r.CityTile;
                    int remaining = range * 1000;
                    if (dist[start] == int.MaxValue || -dist[start] < remaining) { dist[start] = -remaining; queue.Enqueue(start); }
                }

                // sources: finished supply points on tiles we still control (list order = ascending Id, so the result is deterministic)
                foreach (var sp in s.SupplyPoints)
                {
                    if (sp.Owner != c.Index || sp.DaysLeft > 0 || s.Tiles[sp.Tile].Controller != c.Index) continue;
                    int remaining = SupplyPointSystem.EffectiveRange(sim, sp) * 1000;
                    if (dist[sp.Tile] == int.MaxValue || -dist[sp.Tile] < remaining) { dist[sp.Tile] = -remaining; queue.Enqueue(sp.Tile); }
                }

                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    int remaining = -dist[cur];
                    sim.Cache.SuppliedFor[offset + cur] = true;
                    if (remaining <= 0) continue;
                    for (int d = 0; d < TileGraph.MaxDegree; d++)
                    {
                        int nb = sim.Graph.Neighbor(cur, d);
                        if (nb < 0) continue;
                        int ctrl = s.Tiles[nb].Controller;
                        if (db.Terrains[s.Tiles[nb].Terrain].IsWater) continue;
                        if (ctrl != c.Index && !(ctrl >= 0 && sim.Allied(c.Index, ctrl)) && !Pocket(sim, c.Index, nb, ctrl)) continue;
                        int nr = remaining - Logistics.SupplyStepCost(sim, cur, nb) * sim.Graph.StepDistance(cur, d);
                        if (nr < 0) continue;
                        if (dist[nb] != int.MaxValue && -dist[nb] >= nr) continue;
                        dist[nb] = -nr;
                        queue.Enqueue(nb);
                    }
                }
            }
            sim.Cache.SupplyReady = true;
        }
    }

    /// <summary>Units walk their path hex by hex. Time per hex = unit DaysPerHex × terrain MoveCost (+50 % out of supply).</summary>
    public sealed class MovementSystem : ISimSystem
    {
        readonly List<UnitState> buffer = new List<UnitState>();

        public void Tick(Simulation sim)
        {
            var s = sim.State; var db = sim.Db;
            buffer.Clear(); buffer.AddRange(s.Units);
            foreach (var u in buffer)
            {
                if (u.Path.Count == 0 || u.BattleId != 0 || u.TrainingDays > 0 || u.Retreating) u.StillDays = 0;   // no order, fighting, in training (its order waits) or retreating: not "blocked"
                if (u.Path.Count == 0 || u.BattleId != 0) continue;
                if (u.TrainingDays > 0) continue;   // a division in training stays put (its order, if any, waits)
                if (!sim.Cache.UnitById.ContainsKey(u.Id)) continue;

                // blocked for too long (every continue below that does not make progress leaves the counter up): drop the order so the front system / AI plans it again
                // (balance report P3: an order whose way stays closed was never re-planned)
                if (!u.Retreating && sim.Db.Rules.StuckResetDays > 0 && ++u.StillDays > sim.Db.Rules.StuckResetDays) { u.Path.Clear(); u.MoveProgress = 0; u.StillDays = 0; continue; }
                int next = u.Path[0];
                if (!sim.CanEnter(u.Owner, next)) { u.Path.Clear(); u.MoveProgress = 0; continue; }

                if (u.Retreating)
                {
                    // retreat mode (Retreat.cs): never attacks, waits when an enemy division stands in the way (RetreatSystem re-routes), captures nothing
                    if (HasEnemies(sim, u.Owner, next)) continue;
                }
                else
                {
                    // right after a retreat: no walking into hostile land (anti-exploit, Retreat.cs)
                    if (u.RetreatCooldown > 0 && Retreat.IsHostileTile(sim, u.Owner, next)) { u.Path.Clear(); u.MoveProgress = 0; continue; }

                    // enemy units in the next hex -> attack instead of moving
                    if (HasEnemies(sim, u.Owner, next)) { CombatSystem.StartOrJoin(sim, u, next); continue; }

                    // advance rule (Advance.cs): an enemy tile is only captured next to the connected own network and not too far ahead of the flanks.
                    // A refused step ends the order; the division stands and the next order (front system, player) is judged again.
                    if (Advance.CanCapture(sim, u.Owner, next) != null) { u.Path.Clear(); u.MoveProgress = 0; continue; }
                }

                int friendly = 0;
                foreach (var o in sim.Cache.UnitsAt(next)) if (o.Owner == u.Owner || sim.Allied(o.Owner, u.Owner)) friendly++;
                // hard cap: wait for space (above the soft limit units may enter but lose organization). Exception: two full neighbouring hexes whose
                // divisions want to swap places would wait for each other forever (balance report P3), so a mutual swap is let through.
                if (friendly >= sim.StackHard(next) && !WantsToSwap(sim, u, next)) continue;

                var st = Divisions.StatsOf(sim, u);
                long need = Fx.Mul(st.DaysPerHex, Logistics.StepCost(sim, u.Tile, next));
                need = need * Logistics.StepLength(sim, u.Tile, next) / Fx.One;   // days are per standard tile spacing: long steps take longer
                need = need * Fx.One / (Fx.One + s.Countries[u.Owner].Mod(Modifiers.MovementSpeed));
                if (!u.Supplied) need = need * 3 / 2;
                u.MoveProgress += Fx.One;
                u.StillDays = 0;   // the division is making progress (a long step is not "blocked")
                if (u.MoveProgress < need) continue;

                u.MoveProgress -= need;
                if (u.MoveProgress > Fx.One) u.MoveProgress = 0;
                u.Path.RemoveAt(0);
                sim.Cache.MoveUnit(u, next);
                sim.Emit(SimEventType.UnitMoved, u.Owner, u.Id, null);

                if (!u.Retreating) Logistics.Occupy(sim, u, next);   // a retreating division walks through hostile tiles without taking them
            }
        }

        /// <summary>True when a division of the same owner on `next` is itself about to step into u's hex (a head-on swap).</summary>
        static bool WantsToSwap(Simulation sim, UnitState u, int next)
        {
            foreach (var o in sim.Cache.UnitsAt(next))
                if (o.Owner == u.Owner && o.BattleId == 0 && o.Path.Count > 0 && o.Path[0] == u.Tile) return true;
            return false;
        }

        public static bool HasEnemies(Simulation sim, int country, int tile)
        {
            foreach (var o in sim.Cache.UnitsAt(tile)) if (sim.AtWar(country, o.Owner)) return true;
            return false;
        }
    }

    /// <summary>
    /// Battles happen on a defended hex. Each day both sides deal damage based on attack/defense, strength,
    /// terrain, forts, modifiers and AoE-style counters. A unit at 0 organization retreats; at 0 strength it dies.
    /// </summary>
    public sealed class CombatSystem : ISimSystem
    {
        readonly List<UnitState> attackers = new List<UnitState>();
        readonly List<UnitState> defenders = new List<UnitState>();

        public static void StartOrJoin(Simulation sim, UnitState attacker, int tile)
        {
            BattleState battle = null;
            foreach (var b in sim.State.Battles) if (b.Tile == tile && b.AttackerOwner == attacker.Owner) { battle = b; break; }
            if (battle == null)
            {
                int defOwner = -1;
                foreach (var o in sim.Cache.UnitsAt(tile)) if (sim.AtWar(attacker.Owner, o.Owner)) { defOwner = o.Owner; break; }
                battle = new BattleState { Id = sim.State.NextBattleId++, Tile = tile, AttackerOwner = attacker.Owner, DefenderOwner = defOwner };
                sim.State.Battles.Add(battle);
                sim.Emit(SimEventType.BattleStarted, attacker.Owner, tile, null);
            }
            if (!battle.Attackers.Contains(attacker.Id)) battle.Attackers.Add(attacker.Id);
            attacker.BattleId = battle.Id;
        }

        public static bool IsDefending(Simulation sim, UnitState u)
        {
            foreach (var b in sim.State.Battles) if (b.Tile == u.Tile && sim.AtWar(b.AttackerOwner, u.Owner)) return true;
            return false;
        }

        public void Tick(Simulation sim)
        {
            var s = sim.State;
            for (int bi = s.Battles.Count - 1; bi >= 0; bi--)
            {
                var b = s.Battles[bi];
                b.Days++;
                Collect(sim, b);

                if (attackers.Count == 0) { EndBattle(sim, bi, false); continue; }
                if (defenders.Count == 0) { EndBattle(sim, bi, true); continue; }

                Resolve(sim, b);

                // retreats and deaths
                for (int i = defenders.Count - 1; i >= 0; i--)
                {
                    var d = defenders[i];
                    if (d.Strength <= 0) sim.LoseUnit(d, b.AttackerOwner);
                    else if (d.Organization <= 0) Retreat(sim, d, b.AttackerOwner);
                }
                for (int i = attackers.Count - 1; i >= 0; i--)
                {
                    var a = attackers[i];
                    if (a.Strength <= 0) { b.Attackers.Remove(a.Id); sim.LoseUnit(a, b.DefenderOwner); }
                    else if (a.Organization <= 0) { b.Attackers.Remove(a.Id); a.BattleId = 0; a.Path.Clear(); }
                }
            }
        }

        void Collect(Simulation sim, BattleState b)
        {
            attackers.Clear(); defenders.Clear();
            for (int i = b.Attackers.Count - 1; i >= 0; i--)
            {
                UnitState u;
                if (!sim.Cache.UnitById.TryGetValue(b.Attackers[i], out u) || !sim.Graph.IsAdjacent(u.Tile, b.Tile) || u.Organization <= 0)
                {
                    if (u != null)
                    {
                        u.BattleId = 0;
                        // an attacker dropped for organization 0 loses its attack order: SupplySystem restores organization only for divisions with an empty Path,
                        // so keeping the Path left it stuck for ever (balance report P3, 98 % of all stuck division-days)
                        if (u.Organization <= 0) { u.Path.Clear(); u.MoveProgress = 0; }
                    }
                    b.Attackers.RemoveAt(i);
                    continue;
                }
                attackers.Add(u);
            }
            foreach (var u in sim.Cache.UnitsAt(b.Tile)) if (sim.AtWar(b.AttackerOwner, u.Owner)) defenders.Add(u);
        }

        void Resolve(Simulation sim, BattleState b)
        {
            var s = sim.State; var db = sim.Db; var rules = db.Rules;
            var terrain = db.Terrains[s.Tiles[b.Tile].Terrain];
            long fort = 0;
            int region = s.Tiles[b.Tile].Region;
            if (region >= 0 && s.Regions[region].CityTile == b.Tile)
                foreach (var kv in s.Regions[region].Buildings)
                {
                    BuildingDef bd;
                    if (db.BuildingById.TryGetValue(kv.Key, out bd)) fort += bd.FortLevelFx * kv.Value;
                }

            Cycles.OnCombatDay(sim, b.Tile, attackers.Count + defenders.Count);   // battlefield scars
            long atkPower = 0, defPower = 0;
            foreach (var a in attackers) atkPower += Power(sim, a, defenders, true, b.Tile);
            foreach (var d in defenders) defPower += Power(sim, d, attackers, false, b.Tile);
            long zone = region >= 0 && s.Regions[region].BigCity && s.Regions[region].CityZone.Contains(b.Tile) ? Fx.FromDouble(rules.CityZoneDefenseBonus) : 0;
            defPower = Fx.Mul(defPower, Fx.One + terrain.DefenseBonusFx + fort / 10 + zone);

            long scale = Fx.FromDouble(rules.BattleDamageScale);
            long orgMul = Fx.FromDouble(rules.OrgDamageMultiplier);
            long dmgToDef = Fx.Mul(Fx.Mul(atkPower, scale), 800 + s.Rng.NextMilli() * 2 / 5); // ×0.8..1.2
            long dmgToAtt = Fx.Mul(Fx.Mul(defPower, scale), 800 + s.Rng.NextMilli() * 2 / 5);

            long perDef = dmgToDef / defenders.Count, perAtt = dmgToAtt / attackers.Count;
            foreach (var d in defenders) { d.Strength -= perDef / 2; d.Organization -= Fx.Mul(perDef, orgMul); if (d.Organization < 0) d.Organization = 0; }
            foreach (var a in attackers) { a.Strength -= perAtt / 2; a.Organization -= Fx.Mul(perAtt, orgMul); if (a.Organization < 0) a.Organization = 0; }

            // experience channel: every battle day teaches
            long xpMax = Fx.FromDouble(rules.ExperienceMax), xp = Fx.FromDouble(rules.ExperiencePerBattleDay);
            foreach (var a in attackers) a.Experience = Fx.Clamp(a.Experience + Fx.Mul(xp, Fx.One + s.Countries[a.Owner].Mod(Modifiers.ExperienceGain)), 0, xpMax);
            foreach (var d in defenders) d.Experience = Fx.Clamp(d.Experience + Fx.Mul(xp, Fx.One + s.Countries[d.Owner].Mod(Modifiers.ExperienceGain)), 0, xpMax);
            foreach (var d in defenders) d.Trench = Fx.Clamp(d.Trench, 0, Fx.FromDouble(rules.TrenchMax));

            // commanders earn XP for the battle day (once each, however many of his divisions fight)
            Commanders.GrantBattleXp(sim, attackers); Commanders.GrantBattleXp(sim, defenders);
        }

        static long Power(Simulation sim, UnitState u, List<UnitState> enemies, bool attacking, int tile)
        {
            var st = Divisions.StatsOf(sim, u);
            long baseStat = attacking ? st.Attack : st.Defense;
            long strengthRatio = Fx.Div(u.Strength, st.MaxStrength);
            long p = Fx.Mul(baseStat, strengthRatio);
            p = Fx.Mul(p, attacking ? Channels.Attack(sim, u) : Channels.Defense(sim, u, tile));
            if (!u.Supplied) p = p / 2;
            if (attacking && enemies.Count > 0) p = Fx.Mul(p, Legacy.AttackFactor(sim, u.Owner, enemies[0].Owner));   // Revanche

            // counters: average bonus vs enemy categories
            if (st.BonusVs.Count > 0 && enemies.Count > 0)
            {
                long sum = 0;
                foreach (var e in enemies)
                {
                    long bonus;
                    sum += st.BonusVs.TryGetValue(Divisions.StatsOf(sim, e).Category, out bonus) ? bonus : Fx.One;
                }
                p = Fx.Mul(p, sum / enemies.Count);
            }
            return p;
        }

        void Retreat(Simulation sim, UnitState u, int enemy)
        {
            int best = -1;
            for (int d = 0; d < TileGraph.MaxDegree; d++)
            {
                int nb = sim.Graph.Neighbor(u.Tile, d);
                if (nb < 0 || !sim.CanEnter(u.Owner, nb) || MovementSystem.HasEnemies(sim, u.Owner, nb)) continue;
                int ctrl = sim.State.Tiles[nb].Controller;
                if (ctrl != u.Owner && !sim.Allied(ctrl, u.Owner)) continue;
                best = nb; break;
            }
            if (best < 0) { sim.LoseUnit(u, enemy); return; } // encircled
            u.Path.Clear();
            sim.Cache.MoveUnit(u, best);
            sim.Emit(SimEventType.UnitMoved, u.Owner, u.Id, "retreat");
        }

        void EndBattle(Simulation sim, int index, bool attackerWon)
        {
            var b = sim.State.Battles[index];
            if (attackerWon)
            {
                // the healthiest attacker advances into the hex
                UnitState best = null;
                foreach (var a in attackers) if (best == null || a.Organization > best.Organization) best = a;
                if (best != null)
                {
                    best.Path.Clear(); best.Path.Add(b.Tile); // MovementSystem walks it in (respects time + occupation rules)
                }
            }
            foreach (var a in attackers) a.BattleId = 0;
            sim.State.Battles.RemoveAt(index);
            sim.Emit(SimEventType.BattleEnded, b.AttackerOwner, b.Tile, attackerWon ? "won" : "lost");
        }
    }
}
