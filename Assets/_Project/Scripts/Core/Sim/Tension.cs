using System;
using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>One entry of the "why world tension changed" list (GameState.TensionLog, newest last, at most TensionSystem.LogSize).</summary>
    public sealed class TensionCause
    {
        public GameDate Date;
        public string Key;          // localization key of the cause: tension_cause_war | _peace | _region | _capital | _capitulation | _food | _calm
        public int A = -1, B = -1;  // its arguments (country indices, a region index or a count; see TensionSystem)
        public long Amount;         // the change it made (Fx, signed)
    }

    /// <summary>
    /// World tension (week 1 batch, item 3): one world value 0..100 (GameState.Tension, Fx). It rises when a war is declared, a region changes owner
    /// (annexation or a peace deal), a capital city is captured, a country capitulates, and a little every month for each region whose food does not
    /// cover its people; it falls when peace is signed and slowly every day while the world has no war. All weights: rules.json (tension*).
    /// The thresholds 25 / 50 / 75 / 100 only emit a log event ("tension:up:50" / "tension:down:50"); they have NO gameplay effect yet.
    /// Events are read from Simulation.Events: at the end of every tick (this system runs last) and right after a command run between ticks
    /// (Simulation.ExecuteNow), so a paused war declaration counts at once and a save never holds unread causes. Deterministic: no random, fixed order.
    /// </summary>
    public sealed class TensionSystem : ISimSystem
    {
        public const int LogSize = 10;
        public static readonly int[] Thresholds = { 25, 50, 75, 100 };
        public const long Max = 100 * Fx.One;

        public void Tick(Simulation sim)
        {
            Consume(sim);
            var s = sim.State; var r = sim.Db.Rules;
            if (s.Date.Day == 1)
            {
                // the decay of the last month is one line in the log (it was applied day by day)
                if (s.TensionCalm > 0) { Log(sim, "tension_cause_calm", -1, -1, -s.TensionCalm); s.TensionCalm = 0; }
                if (r.TensionFoodDeficitRegion > 0)
                {
                    int n = FoodShortRegions(sim);
                    if (n > 0) Add(sim, "tension_cause_food", n, -1, Fx.FromDouble(r.TensionFoodDeficitRegion) * n);
                }
            }
            if (s.Wars.Count == 0 && r.TensionDecayPerDay > 0 && s.Tension > 0)
            {
                long d = Change(sim, -Fx.FromDouble(r.TensionDecayPerDay));
                s.TensionCalm -= d;
            }
            Cycles.CheckGreatComing(sim);   // Cycles mode: 100 ends the cycle
        }

        /// <summary>Reads the events not read yet (Simulation.TensionSeen .. Events.Count) and applies their tension.</summary>
        public static void Consume(Simulation sim)
        {
            var s = sim.State; var r = sim.Db.Rules; var ev = sim.Events;
            for (int i = sim.TensionSeen; i < ev.Count; i++)
            {
                var e = ev[i];
                switch (e.Type)
                {
                    case SimEventType.WarDeclared:
                        if (e.Text != null && e.Text.StartsWith("joined:")) break;   // an ally joining is not a new war
                        Add(sim, "tension_cause_war", e.Country, e.Other, Fx.FromDouble(r.TensionWarDeclared));
                        break;
                    case SimEventType.PeaceMade:
                        if (e.Text == "war_over") break;                                // a side vanished (capitulation counted already): nobody signed anything
                        Add(sim, "tension_cause_peace", e.Country, e.Other, -Fx.FromDouble(r.TensionPeace));
                        break;
                    case SimEventType.RegionOwnerChanged:                               // annexation at a capitulation, or a region given in a peace deal
                        Add(sim, "tension_cause_region", e.Country, e.Other, Fx.FromDouble(r.TensionRegionTransferred));
                        break;
                    case SimEventType.CountryDefeated:
                        Add(sim, "tension_cause_capitulation", e.Country, -1, Fx.FromDouble(r.TensionCapitulation));
                        break;
                    case SimEventType.TileControllerChanged:
                    {
                        int tile = e.Other, by = e.Country;
                        if (tile < 0 || tile >= s.Tiles.Length || by < 0) break;
                        int reg = s.Tiles[tile].Region;
                        if (reg < 0 || s.Regions[reg].CityTile != tile) break;
                        int owner = s.Regions[reg].Owner;
                        if (owner < 0 || owner == by || s.Countries[owner].CapitalRegion != reg) break;
                        Add(sim, "tension_cause_capital", by, owner, Fx.FromDouble(r.TensionCapitalCaptured));
                        break;
                    }
                }
            }
            sim.TensionSeen = ev.Count;
        }

        /// <summary>Applies a change and logs it (when it changed anything).</summary>
        public static void Add(Simulation sim, string key, int a, int b, long amount)
        {
            long applied = Change(sim, Legacy.TensionRise(sim, amount));   // a living Peacemaker makes every rise smaller
            if (applied != 0) { Log(sim, key, a, b, applied); Cycles.OnTension(sim, sim.State.TensionLog[sim.State.TensionLog.Count - 1]); }
        }

        /// <summary>Moves the value by delta, clamped to 0..100; emits "tension:up:T" / "tension:down:T" for every threshold crossed. Returns the applied change.</summary>
        public static long Change(Simulation sim, long delta)
        {
            var s = sim.State;
            long old = s.Tension, now = old + delta;
            if (now < 0) now = 0; if (now > Max) now = Max;
            s.Tension = now;
            foreach (int t in Thresholds)
            {
                long v = t * Fx.One;
                if (old < v && now >= v) sim.Emit(SimEventType.Message, -1, t, "tension:up:" + t);
                else if (old >= v && now < v) sim.Emit(SimEventType.Message, -1, t, "tension:down:" + t);
            }
            return now - old;
        }

        static void Log(Simulation sim, string key, int a, int b, long amount)
        {
            var log = sim.State.TensionLog;
            log.Add(new TensionCause { Date = sim.State.Date, Key = key, A = a, B = b, Amount = amount });
            while (log.Count > LogSize) log.RemoveAt(0);
        }

        /// <summary>Regions (held by anybody) whose food does not cover their people today (the same rule as Economy.Food).</summary>
        public static int FoodShortRegions(Simulation sim)
        {
            long perMillion = Fx.FromDouble(sim.Db.Rules.FoodPerMillionPeople);
            int n = 0;
            foreach (var r in sim.State.Regions)
            {
                if (r.Controller < 0) continue;
                if (r.FoodFx - Fx.Mul(perMillion, r.Population * Fx.One / 1000000) < 0) n++;
            }
            return n;
        }

        /// <summary>The highest threshold at or below the value (0 = none).</summary>
        public static int Level(long tension)
        {
            int lv = 0; foreach (int t in Thresholds) if (tension >= t * Fx.One) lv = t;
            return lv;
        }
    }
}
