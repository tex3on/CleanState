using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Who joins a war and when. Allies that border any enemy join at once (the war is on their border). The others wait:
    /// after Rules.AllyJoinDelayDays they join only if their side is losing (some pair of neighbouring members has a power ratio below 1 against it)
    /// or, on the defending side, because their partner was attacked. Works the same for the human player and the AI (no restriction on either).
    /// State: WarState.PendingAttackers / PendingDefenders; the delay counts from WarState.StartTick.
    /// </summary>
    public static class WarCoalitions
    {
        /// <summary>Called by DeclareWarCommand with a fresh war that has the declarer and the target only: adds the allies that join at once, queues the rest.</summary>
        public static void Recruit(Simulation sim, WarState war)
        {
            var adj = WarEvaluation.OwnerAdjacency(sim);
            List<int> attAllies, defAllies, attNow, defNow;
            WarEvaluation.Sides(sim, adj, war.Declarer, war.Target, out attAllies, out defAllies, out attNow, out defNow);
            // Old Oaths (legacy card): a country sworn to the declarer or the target joins its war at once (the minus of the card)
            foreach (int m in attAllies) { if (attNow.Contains(m) || Legacy.SwornTo(sim, m, war.Declarer)) war.Attackers.Add(m); else war.PendingAttackers.Add(m); }
            foreach (int m in defAllies) { if (defNow.Contains(m) || Legacy.SwornTo(sim, m, war.Target)) war.Defenders.Add(m); else war.PendingDefenders.Add(m); }
        }

        /// <summary>Daily-ish step (DiplomacySystem, every 7 days): lets waiting allies join. Deterministic: wars, sides and allies are walked in list order.</summary>
        public static void Step(Simulation sim)
        {
            var s = sim.State;
            bool[] adj = null; long[] power = null;
            foreach (var w in s.Wars.ToArray())
            {
                if (w.PendingAttackers.Count == 0 && w.PendingDefenders.Count == 0) continue;
                if (adj == null) { adj = WarEvaluation.OwnerAdjacency(sim); power = new long[s.Countries.Count]; for (int i = 0; i < power.Length; i++) power[i] = -1; }
                long days = s.Tick - w.StartTick;
                StepSide(sim, w, adj, power, true, days);
                StepSide(sim, w, adj, power, false, days);
            }
        }

        static void StepSide(Simulation sim, WarState w, bool[] adj, long[] power, bool attackers, long days)
        {
            var s = sim.State; int n = s.Countries.Count;
            var pending = attackers ? w.PendingAttackers : w.PendingDefenders;
            var own = attackers ? w.Attackers : w.Defenders;
            var enemy = attackers ? w.Defenders : w.Attackers;
            foreach (int p in pending.ToArray())
            {
                if (!s.Countries[p].Alive || w.Attackers.Contains(p) || w.Defenders.Contains(p)) { pending.Remove(p); continue; }
                string why = null;
                foreach (int e in enemy) if (adj[p * n + e]) { why = "border"; break; }            // the front reached it meanwhile
                if (why == null && days >= sim.Db.Rules.AllyJoinDelayDays)
                {
                    // defenders: the partner they are bound to was attacked and is still in the war; attackers: only when their side is losing somewhere
                    if (!attackers) { if (w.Target >= 0 ? w.Defenders.Contains(w.Target) : w.Defenders.Count > 0) why = "partner_attacked"; }
                    else if (Losing(sim, own, enemy, adj, power)) why = "side_losing";
                }
                if (why == null) continue;
                pending.Remove(p); own.Add(p);
                sim.Cache.FrontsDirty = true; sim.Cache.InvalidateNetwork();
                string tag = s.Countries[p].Tag;
                if (attackers) sim.Emit(SimEventType.WarDeclared, p, enemy.Count > 0 ? enemy[0] : w.Target, "joined:" + s.Countries[w.Declarer >= 0 ? w.Declarer : own[0]].Tag);
                else sim.Emit(SimEventType.WarDeclared, enemy.Count > 0 ? enemy[0] : w.Declarer, p, "joined:" + s.Countries[w.Target >= 0 ? w.Target : own[0]].Tag);
                sim.Debug("war#" + w.Id + " ally " + tag + " joined the " + (attackers ? "attackers" : "defenders") + " (" + why + ") after " + days + " days");
            }
        }

        /// <summary>The side is losing on some front: the members of the side that border an enemy member have less power together than that enemy (ratio below 1).</summary>
        static bool Losing(Simulation sim, List<int> side, List<int> enemy, bool[] adj, long[] power)
        {
            int n = sim.State.Countries.Count;
            foreach (int e in enemy)
            {
                long facing = 0; bool any = false;
                foreach (int x in side) if (adj[x * n + e]) { facing += PowerOf(sim, power, x); any = true; }
                if (any && facing < PowerOf(sim, power, e)) return true;
            }
            return false;
        }

        static long PowerOf(Simulation sim, long[] cache, int country)
        {
            if (cache[country] < 0) cache[country] = WarEvaluation.Power(sim, country);
            return cache[country];
        }
    }
}
