using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Retreat mode. The advance rule (Advance.cs) forbids capturing tiles on the way, so a division stranded on a closed big-city region, in a cut-off group or at
    /// organization 0 had no legal way home. A retreating division walks to the nearest own/allied tile that is connected to its supply network and supplied.
    /// While it retreats it may WALK THROUGH hostile tiles WITHOUT capturing them (no controller change, no occupation, not counted as a besieger or as a supply
    /// pocket) but it never attacks, never steps onto a tile with an enemy division and never stops on hostile ground by choice.
    ///
    /// Who may retreat (Need): a division of a country at war that is NOT at home (own/allied tile, in the network, supplied) and
    ///   * has organization below retreatOrgThreshold, or
    ///   * stood more than retreatCutoffDays on an own tile outside the network that no enclave timer covers (UnitState.StrandedDays), or
    ///   * stood more than retreatSiegeDays on a tile of a big-city region closed by the city holder and is not part of the siege/attack order there (ClosedRegionDays).
    /// Anti-exploit: nobody at home can retreat (so it cannot be used to teleport forward); the destination is own/allied, supplied, in the network, has room, is
    /// at most retreatMaxSteps away and not deeper (NetPen) than the start when the start is in the network; a retreating division ignores every other order;
    /// after the retreat it cannot walk into hostile land for retreatCooldownDays (UnitState.RetreatCooldown).
    /// Who starts it: RetreatCommand (human, manual), RetreatSystem for AI countries and for countries with AutoCover.
    /// State: UnitState.Retreating / RetreatCooldown / StrandedDays / ClosedRegionDays.
    /// </summary>
    public static class Retreat
    {
        public static bool Friendly(Simulation sim, int owner, int ctrl) { return ctrl >= 0 && (ctrl == owner || sim.Allied(owner, ctrl)); }

        /// <summary>Own/allied tile, connected to the supply network and supplied: nothing to retreat from.</summary>
        public static bool IsHome(Simulation sim, UnitState u)
        {
            return Friendly(sim, u.Owner, sim.State.Tiles[u.Tile].Controller) && sim.Cache.InNetwork(u.Owner, u.Tile) && sim.Cache.IsSupplied(u.Owner, u.Tile);
        }

        /// <summary>A tile a division of `owner` would be attacking or capturing by entering: held by a country at war with it, or holding an enemy division.</summary>
        public static bool IsHostileTile(Simulation sim, int owner, int tile)
        {
            int ctrl = sim.State.Tiles[tile].Controller;
            if (ctrl >= 0 && ctrl != owner && !sim.Allied(owner, ctrl) && sim.AtWar(owner, ctrl)) return true;
            return MovementSystem.HasEnemies(sim, owner, tile);
        }

        /// <summary>A tile of a big-city region whose city (not the city hex itself) is held by the enemy that also holds this tile: the big-city rule lets divisions stand there.</summary>
        public static bool InClosedRegion(Simulation sim, UnitState u)
        {
            var s = sim.State;
            int ctrl = s.Tiles[u.Tile].Controller;
            if (ctrl < 0 || ctrl == u.Owner || sim.Allied(u.Owner, ctrl) || !sim.AtWar(u.Owner, ctrl)) return false;
            int ri = s.Tiles[u.Tile].Region;
            if (ri < 0) return false;
            var r = s.Regions[ri];
            return r.BigCity && r.CityTile >= 0 && r.CityTile != u.Tile && s.Tiles[r.CityTile].Controller == ctrl;
        }

        /// <summary>The division takes part in the siege or the attack on the region it stands in (it stands on the city hex, walks to it, or its direction attacks the region).</summary>
        static bool SiegeOrder(Simulation sim, UnitState u)
        {
            var s = sim.State; int ri = s.Tiles[u.Tile].Region;
            if (ri < 0) return false;
            if (u.Path.Count > 0 && s.Tiles[u.Path[u.Path.Count - 1]].Region == ri) return true;
            if (u.Direction > 0)
            {
                FrontState f; var dir = FrontSystem.DirectionById(sim, u.Direction, out f);
                if (dir != null && dir.Mode == 1 && dir.TargetRegion == ri) return true;
            }
            return false;
        }

        /// <summary>"org" / "cutoff" / "siege" when the division should retreat now, else null.</summary>
        public static string Need(Simulation sim, UnitState u)
        {
            var rules = sim.Db.Rules;
            if (u.Retreating || u.TrainingDays > 0 || !sim.IsAtAnyWar(u.Owner) || IsHome(sim, u)) return null;
            long max = Divisions.StatsOf(sim, u).MaxOrganization;
            if (u.Organization < Fx.Mul(max, Fx.FromDouble(rules.RetreatOrgThreshold))) return "org";
            if (u.StrandedDays > rules.RetreatCutoffDays) return "cutoff";
            if (u.ClosedRegionDays > rules.RetreatSiegeDays && !SiegeOrder(sim, u)) return "siege";
            return null;
        }

        /// <summary>Valid end of a retreat: own/allied, connected, supplied tile.</summary>
        static bool IsDestination(Simulation sim, UnitState u, int tile, int maxPen)
        {
            if (!Friendly(sim, u.Owner, sim.State.Tiles[tile].Controller) || !sim.Cache.IsSupplied(u.Owner, tile)) return false;
            int pen = sim.Cache.NetPen(u.Owner, tile);
            if (pen < 0 || (maxPen >= 0 && pen > maxPen)) return false;
            return true;
        }

        /// <summary>Path (tiles after the start) to the nearest valid destination within retreatMaxSteps, never over a tile holding an enemy division. null = no way.</summary>
        public static List<int> FindPath(Simulation sim, UnitState u)
        {
            var g = sim.Graph; var cache = sim.Cache;
            int steps = sim.Db.Rules.RetreatMaxSteps;
            int startPen = cache.NetPen(u.Owner, u.Tile);   // in the network (but unsupplied): never retreat deeper than where we stand
            int stamp = cache.BeginScratch();
            var q = cache.ScratchQueue; var depth = cache.ScratchDepth;
            var parent = new List<int>();
            q.Clear(); depth.Clear();
            q.Add(u.Tile); depth.Add(0); parent.Add(-1); cache.Mark(u.Tile, stamp);
            for (int i = 0; i < q.Count; i++)
            {
                int cur = q[i], dcur = depth[i];
                if (dcur >= steps) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = g.Neighbor(cur, d);
                    if (nb < 0 || !cache.Mark(nb, stamp) || !sim.CanEnter(u.Owner, nb) || MovementSystem.HasEnemies(sim, u.Owner, nb)) continue;
                    q.Add(nb); depth.Add(dcur + 1); parent.Add(i);
                    if (!IsDestination(sim, u, nb, startPen) || RoomAt(sim, u, nb) <= 0) continue;
                    var path = new List<int>();
                    for (int k = q.Count - 1; k > 0; k = parent[k]) path.Add(q[k]);
                    path.Reverse();
                    return path;
                }
            }
            return null;
        }

        /// <summary>Free places on a tile before the soft stack limit (a retreat does not pile divisions up).</summary>
        static int RoomAt(Simulation sim, UnitState u, int tile)
        {
            int n = 0;
            foreach (var o in sim.Cache.UnitsAt(tile)) if (o.Owner == u.Owner || sim.Allied(o.Owner, u.Owner)) n++;
            foreach (var o in sim.State.Units) if (o.Retreating && o.Id != u.Id && o.Owner == u.Owner && o.Path.Count > 0 && o.Path[o.Path.Count - 1] == tile) n++;
            return sim.StackSoft(tile) - n;
        }

        /// <summary>Starts the retreat of a division that needs it. False when there is no way home. `manual` = a RetreatCommand (the division is pinned like after any manual order).</summary>
        public static bool Begin(Simulation sim, UnitState u, bool manual)
        {
            string reason = Need(sim, u);
            if (reason == null) return false;
            var path = FindPath(sim, u);
            if (path == null) return false;
            if (u.BattleId != 0)
            {
                foreach (var b in sim.State.Battles) if (b.Id == u.BattleId) b.Attackers.Remove(u.Id);
                u.BattleId = 0;
            }
            u.Retreating = true; u.Path = path; u.MoveProgress = 0;
            if (manual) { u.Pinned = true; u.Direction = 0; }
            sim.Emit(SimEventType.Message, u.Owner, u.Id, "retreat:" + (manual ? "manual:" : "auto:") + reason);
            return true;
        }

        public static void End(Simulation sim, UnitState u, bool arrived)
        {
            u.Retreating = false; u.MoveProgress = 0;
            if (!arrived) u.Path.Clear();
            u.RetreatCooldown = sim.Db.Rules.RetreatCooldownDays;
            sim.Emit(SimEventType.Message, u.Owner, u.Id, arrived ? "retreat:done" : "retreat:abort");
        }
    }

    /// <summary>
    /// Daily retreat upkeep, after combat/siege/enclaves and before the front system and the AI: counts stranded days, keeps retreats on course (re-routes around enemy
    /// divisions, ends them on arrival or when no way is left), runs the cooldown, and starts retreats by itself for AI countries and for countries with AutoCover.
    /// </summary>
    public sealed class RetreatSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State;
            HashSet<int> covered = null;   // tiles with an enclave timer: the enclave rule decides them
            foreach (var u in s.Units.ToArray())
            {
                bool war = sim.IsAtAnyWar(u.Owner);
                int ctrl = s.Tiles[u.Tile].Controller;
                bool stranded = false;
                if (war && Retreat.Friendly(sim, u.Owner, ctrl) && u.CutOffDays == 0 && !sim.Cache.InNetwork(u.Owner, u.Tile))
                {
                    if (covered == null) { covered = new HashSet<int>(); foreach (var t in s.EnclaveTimers) covered.Add(t.Tile); }
                    stranded = !covered.Contains(u.Tile);
                }
                u.StrandedDays = stranded ? u.StrandedDays + 1 : 0;
                u.ClosedRegionDays = war && Retreat.InClosedRegion(sim, u) ? u.ClosedRegionDays + 1 : 0;
                if (u.RetreatCooldown > 0) u.RetreatCooldown--;

                if (u.Retreating) { Follow(sim, u); continue; }
                var c = s.Countries[u.Owner];
                if ((c.IsAI || c.AutoCover) && Retreat.Need(sim, u) != null) Retreat.Begin(sim, u, false);
            }
        }

        /// <summary>One day of a retreat: arrived, still on course, re-routed, or given up.</summary>
        static void Follow(Simulation sim, UnitState u)
        {
            var s = sim.State;
            bool atEnd = u.Path.Count == 0;
            if (atEnd && Retreat.IsHome(sim, u)) { Retreat.End(sim, u, true); return; }
            // the destination must still be own, connected and supplied (supply and controllers change while the division walks): otherwise find another one
            int end = atEnd ? u.Tile : u.Path[u.Path.Count - 1];
            bool endOk = !atEnd && Retreat.Friendly(sim, u.Owner, s.Tiles[end].Controller) && sim.Cache.InNetwork(u.Owner, end) && sim.Cache.IsSupplied(u.Owner, end);
            bool blocked = !atEnd && (!sim.CanEnter(u.Owner, u.Path[0]) || MovementSystem.HasEnemies(sim, u.Owner, u.Path[0]));
            if (atEnd || !endOk || blocked)
            {
                var path = Retreat.FindPath(sim, u);
                if (path == null) { Retreat.End(sim, u, false); return; }
                u.Path = path; u.MoveProgress = 0;
            }
        }
    }
}
