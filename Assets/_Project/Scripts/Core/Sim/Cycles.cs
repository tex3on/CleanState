using System;
using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// The game mode "Cycles" (week 2 batch, items 4-8). The world plays until world tension reaches 100; then the Great Coming ends the cycle:
    /// EndCycle records the summary (CycleRecord), leaves scars, offers every country three legacy cards (the AI chooses at once) and sets
    /// GameState.CycleOver, which stops the clock (Simulation.Tick runs commands only). When every offer is answered (ReadyToReset), the Game layer
    /// (or a headless driver) calls Rebuild: the world is built again from the 1345 scenario, with the cycle number, the history, the scars,
    /// the legacy cards and the human country carried over, then the cards, the scar hubs and the winner's penalty are applied.
    /// In Sandbox mode nothing of this happens: tension stays at 100 (the threshold logs one line).
    /// Counters of the running cycle (GameState.Cycle) are kept in every mode; hooks are called from the places where things happen.
    /// </summary>
    public static class Cycles
    {
        // ------------------------------------------------------------------ the running cycle
        /// <summary>Resets the counters of the running cycle (game start, every reset).</summary>
        public static void Begin(Simulation sim)
        {
            var s = sim.State; int n = s.Countries.Count;
            var run = new CycleRun { StartDate = s.Date, StartTick = s.Tick };
            foreach (var r in s.Regions) run.StartOwners.Add(r.Owner);
            for (int i = 0; i < n; i++)
            {
                int k = 0; foreach (var r in s.Regions) if (r.Owner == i) k++;
                run.Countries.Add(new CycleCountryStats { RegionsStart = k });
            }
            run.TileKills = new int[s.Tiles.Length]; run.TileCombat = new int[s.Tiles.Length]; run.TileFront = new int[s.Tiles.Length];
            run.PairWarDays = new int[n * n];
            s.Cycle = run;
        }

        static CycleCountryStats St(Simulation sim, int country)
        {
            var run = sim.State.Cycle;
            return run != null && country >= 0 && country < run.Countries.Count ? run.Countries[country] : null;
        }

        /// <summary>A war ended by a signed deal (PeaceDeal.EndWar): the issuer's side won, the other side lost; everybody signed a peace.</summary>
        public static void OnDeal(Simulation sim, List<int> attackers, List<int> defenders, int issuer)
        {
            bool attWon = attackers.Contains(issuer);
            foreach (int c in attackers) { var st = St(sim, c); if (st == null) continue; st.PeaceDeals++; if (attWon) st.WarsWon++; else st.WarsLost++; }
            foreach (int c in defenders) { var st = St(sim, c); if (st == null) continue; st.PeaceDeals++; if (attWon) st.WarsLost++; else st.WarsWon++; }
        }

        /// <summary>A white peace between two countries (DiplomacySystem.MakePeace): a draw for both, a signed peace for both.</summary>
        public static void OnWhitePeace(Simulation sim, int a, int b)
        {
            var sa = St(sim, a); if (sa != null) { sa.WarsDrawn++; sa.PeaceDeals++; }
            var sb = St(sim, b); if (sb != null) { sb.WarsDrawn++; sb.PeaceDeals++; }
        }

        /// <summary>A war ended because one side has nobody left: the survivors won it (the defeated count their loss at the capitulation).</summary>
        public static void OnWarOver(Simulation sim, List<int> survivors) { foreach (int c in survivors) { var st = St(sim, c); if (st != null) st.WarsWon++; } }

        public static void OnCapitulation(Simulation sim, int country) { var st = St(sim, country); if (st != null) st.WarsLost++; }
        public static void OnAlliance(Simulation sim, int a, int b) { var sa = St(sim, a); if (sa != null) sa.Alliances++; var sb = St(sim, b); if (sb != null) sb.Alliances++; }
        public static void OnBuilding(Simulation sim, int country) { var st = St(sim, country); if (st != null) st.Buildings++; }

        public static void OnRegionTransferred(Simulation sim, int from, int to)
        {
            if (from < 0 || to < 0 || from == to) return;
            var a = St(sim, to); if (a != null) a.RegionsConquered++;
            var b = St(sim, from); if (b != null) b.RegionsLost++;
        }

        /// <summary>A division was destroyed on `tile` by an enemy (Simulation.LoseUnit with a killer).</summary>
        public static void OnKill(Simulation sim, int tile)
        {
            var run = sim.State.Cycle;
            if (run != null && run.TileKills != null && tile >= 0 && tile < run.TileKills.Length) run.TileKills[tile]++;
        }

        /// <summary>One battle day on `tile` with `divisions` divisions in it (CombatSystem).</summary>
        public static void OnCombatDay(Simulation sim, int tile, int divisions)
        {
            var run = sim.State.Cycle;
            if (run != null && run.TileCombat != null && tile >= 0 && tile < run.TileCombat.Length) run.TileCombat[tile] += divisions;
        }

        /// <summary>The largest single rise of tension (TensionSystem.Add) becomes the cycle's biggest event; ties keep the earlier one.</summary>
        public static void OnTension(Simulation sim, TensionCause cause)
        {
            var run = sim.State.Cycle;
            if (run == null || cause.Amount <= 0) return;
            if (run.Biggest == null || cause.Amount > run.Biggest.Amount)
                run.Biggest = new TensionCause { Date = cause.Date, Key = cause.Key, A = cause.A, B = cause.B, Amount = cause.Amount };
        }

        // ------------------------------------------------------------------ the Great Coming
        /// <summary>Called after every tension change (end of the tick, after a command): in Cycles mode, tension at 100 ends the cycle.</summary>
        public static void CheckGreatComing(Simulation sim)
        {
            var s = sim.State;
            if (s.GameMode != GameModes.Cycles || s.CycleOver || s.Tension < TensionSystem.Max) return;
            EndCycle(sim);
        }

        /// <summary>
        /// Ends the running cycle: the record (stats of every country, the biggest event, the winner, the owners at the end), the scars, a card offer for
        /// every country (the AI takes its card now), CycleOver. Emits Message "cycle:end:N". Deterministic (State.Rng for the offers only).
        /// </summary>
        public static void EndCycle(Simulation sim)
        {
            var s = sim.State; var r = sim.Db.Rules; int n = s.Countries.Count;
            if (s.Cycle == null || s.Cycle.TileKills == null) Begin(sim);
            var run = s.Cycle;
            s.CycleOver = true;
            var rec = new CycleRecord { Number = s.CycleNumber, Start = run.StartDate, End = s.Date, Days = s.Tick - run.StartTick, Biggest = run.Biggest };
            foreach (var rg in s.Regions) rec.EndOwners.Add(rg.Owner);
            int best = -1, bestN = -1;
            for (int i = 0; i < n; i++)
            {
                var st = run.Countries[i]; int now = 0; foreach (var rg in s.Regions) if (rg.Owner == i) now++;
                rec.Countries.Add(new CycleCountryRecord
                {
                    RegionsStart = st.RegionsStart, RegionsEnd = now, WarsWon = st.WarsWon, WarsLost = st.WarsLost, WarsDrawn = st.WarsDrawn,
                    PeaceDeals = st.PeaceDeals, Alliances = st.Alliances, Buildings = st.Buildings, RegionsConquered = st.RegionsConquered, RegionsLost = st.RegionsLost,
                    Alive = s.Countries[i].Alive, Style = Legacy.DetectStyle(r, st)
                });
                if (now > bestN) { bestN = now; best = i; }
            }
            rec.Winner = best;
            int nb, nf; Scars.Make(sim, out nb, out nf);
            rec.NewBattleScars = nb; rec.NewFrontierScars = nf;
            s.CycleHistory.Add(rec);

            // card targets: who took most of our regions (Revanche), which neighbour we were at war with least (Old Oaths)
            var taken = new int[n * n];
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                int a = ri < run.StartOwners.Count ? run.StartOwners[ri] : -1, b = s.Regions[ri].Owner;
                if (a >= 0 && b >= 0 && a != b) taken[a * n + b]++;
            }
            var adj = StartAdjacency(sim, run.StartOwners);
            s.LegacyOffers.Clear();
            for (int i = 0; i < n; i++)
            {
                int rev = -1, revN = 0;
                for (int o = 0; o < n; o++) if (o != i && taken[i * n + o] > revN) { revN = taken[i * n + o]; rev = o; }
                int oath = -1, oathDays = int.MaxValue, oathRel = int.MinValue;
                for (int o = 0; o < n; o++)
                {
                    if (o == i || !adj[i * n + o]) continue;
                    int days = run.PairWarDays[Math.Min(i, o) * n + Math.Max(i, o)], rel = sim.Relation(i, o);
                    if (days < oathDays || (days == oathDays && rel > oathRel)) { oathDays = days; oathRel = rel; oath = o; }
                }
                s.LegacyOffers.Add(Legacy.MakeOffer(sim, i, rec.Countries[i].Style, rev, oath));
            }
            // the AI chooses now (ascending country index); the human offers wait for ChooseLegacyCommand
            for (int i = 0; i < n; i++)
            {
                if (!s.Countries[i].IsAI) continue;
                var offer = Legacy.OfferOf(s, i); if (offer == null) continue;
                string card, replace; Legacy.AiChoose(sim, offer, out card, out replace);
                if (card == null) { s.LegacyOffers.Remove(offer); continue; }
                Legacy.ApplyChoice(sim, i, card, replace);
            }
            s.LegacyOffers.RemoveAll(o => o.Cards.Count == 0);
            sim.Emit(SimEventType.Message, -1, s.CycleNumber, "cycle:end:" + s.CycleNumber);
            sim.Debug("cycle " + s.CycleNumber + " ends after " + rec.Days + " days, winner " + (best >= 0 ? s.Countries[best].Tag : "-") + ", scars +" + nb + "/" + nf);
        }

        /// <summary>True when the cycle is over and every country has answered its card offer: the world can be rebuilt.</summary>
        public static bool ReadyToReset(GameState s) { return s.CycleOver && s.LegacyOffers.Count == 0; }

        /// <summary>Countries that shared a land border at the start of the cycle (from the region owners then and the region links).</summary>
        static bool[] StartAdjacency(Simulation sim, List<int> owners)
        {
            var s = sim.State; int n = s.Countries.Count; var adj = new bool[n * n];
            foreach (var l in s.Links)
            {
                int a = l.A < owners.Count ? owners[l.A] : -1, b = l.B < owners.Count ? owners[l.B] : -1;
                if (a < 0 || b < 0 || a == b) continue;
                adj[a * n + b] = adj[b * n + a] = true;
            }
            return adj;
        }

        // ------------------------------------------------------------------ the reset
        /// <summary>
        /// The next cycle: a fresh world from the scenario (ScenarioBuilder.Build + StartGame), with the game mode, the cycle number + 1, the history,
        /// the scars, the ghost borders (owners at the end of the last cycle), the human country and every country's legacy carried over; its own
        /// random stream (the scenario seed mixed with the cycle number); then the legacy cards, the old-frontier hubs and the winner's penalty.
        /// Pure function of (definitions, scenario, map, old state): every machine rebuilds the same world.
        /// </summary>
        public static Simulation Rebuild(Database db, ScenarioDef scenario, MapData map, GameState old)
        {
            var s = ScenarioBuilder.Build(db, scenario, map);
            s.GameMode = old.GameMode;
            s.CycleNumber = old.CycleNumber + 1;
            s.CycleHistory = old.CycleHistory;
            s.Scars = old.Scars;
            s.Rng = new DeterministicRandom((scenario.Seed ^ 0xA5A5A5A5UL) + (ulong)s.CycleNumber * 0x9E3779B97F4A7C15UL);
            var last = old.CycleHistory.Count > 0 ? old.CycleHistory[old.CycleHistory.Count - 1] : null;
            s.GhostOwners = last != null ? new List<int>(last.EndOwners) : new List<int>();
            s.PlayerCountry = old.PlayerCountry;
            for (int i = 0; i < s.Countries.Count && i < old.Countries.Count; i++)
            {
                s.Countries[i].IsAI = old.Countries[i].IsAI;
                s.Countries[i].AutoCover = old.Countries[i].AutoCover;
                s.Countries[i].Legacy = old.Countries[i].Legacy;
            }
            var sim = ScenarioBuilder.StartGame(db, s, scenario);   // also Cycles.Begin (fresh counters)
            ApplyStart(sim, last);
            sim.Cache.InvalidateNetwork();
            sim.Events.Clear(); sim.TensionSeen = 0;
            return sim;
        }

        /// <summary>The legacy cards, then a ready hub on each country's best old-frontier tile, then the winner's penalty (neighbours CycleWinnerOpinion).</summary>
        static void ApplyStart(Simulation sim, CycleRecord last)
        {
            var s = sim.State; int n = s.Countries.Count;
            var adj = WarEvaluation.OwnerAdjacency(sim);
            Legacy.ApplyStart(sim, adj);
            Scars.FrontierHubs(sim);
            if (last != null && last.Winner >= 0 && last.Winner < n && s.Countries[last.Winner].Alive)
            {
                int w = last.Winner, v = (int)Math.Round(sim.Db.Rules.CycleWinnerOpinion);
                for (int o = 0; o < n; o++) if (o != w && adj[w * n + o]) sim.AddRelation(w, o, v);
            }
        }
    }

    /// <summary>
    /// Counters of the running cycle that need a daily look (front lines and the days each pair is at war), sampled every Rules.CycleFrontSampleDays.
    /// Runs after the AI and before TensionSystem. Reads the state only to count.
    /// </summary>
    public sealed class CycleSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State; var run = s.Cycle; int every = sim.Db.Rules.CycleFrontSampleDays;
            if (sim.Db.Rules.LegacyOathsYears > 0 && s.Tick == sim.Db.Rules.LegacyOathsYears * 365L) Legacy.BreakOaths(sim);   // the cycle's tick starts at 0 at every reset
            if (run == null || run.TileFront == null || every <= 0 || s.Wars.Count == 0 || s.Tick % every != 0) return;
            int n = s.Countries.Count;
            foreach (var w in s.Wars)
                foreach (int a in w.Attackers) foreach (int b in w.Defenders)
                    if (a != b && a < n && b < n) run.PairWarDays[Math.Min(a, b) * n + Math.Max(a, b)] += every;
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                int c = s.Tiles[t].Controller; if (c < 0) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(t, d);
                    if (nb < 0) continue;
                    int c2 = s.Tiles[nb].Controller;
                    if (c2 >= 0 && c2 != c && sim.Cache.AtWarFast(c, c2)) { run.TileFront[t] += every; break; }
                }
            }
        }
    }
}
