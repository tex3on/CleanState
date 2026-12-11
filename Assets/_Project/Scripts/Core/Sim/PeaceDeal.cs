using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Peace deals: the winner side of a war buys regions of the losing side with its war score and the whole war ends.
    ///  - Cost of a region (RegionCost) = base + development + population + big city + capital, times a factor that falls with the share of the region the winner side already occupies.
    ///  - A deal is valid only if the total cost is at most the winner's score and every losing country keeps at least one region.
    ///  - Regions change owner as a whole (DiplomacySystem.TransferRegion): all tiles, buildings and the city; supply points on them are removed; unrest follows.
    ///  - Everything else the winner side occupies goes back to its owner; the war ends for all members; the pairs get a truce (the AI does not declare again for WarTruceDays).
    /// The AI part (AiDemands, LoserAccepts, Exhaustion) is deterministic and number-driven (rules.json).
    /// </summary>
    public static class PeaceDeal
    {
        public static List<int> Side(WarState w, bool attackers) { return attackers ? w.Attackers : w.Defenders; }

        public static WarState FindWar(Simulation sim, int id)
        {
            foreach (var w in sim.State.Wars) if (w.Id == id) return w;
            return null;
        }

        /// <summary>The war leader of a side: the declarer (attackers) / the target (defenders) while still in the war, else the first member.</summary>
        public static int Leader(WarState w, bool attackers)
        {
            var l = Side(w, attackers);
            if (l.Count == 0) return -1;
            int pref = attackers ? w.Declarer : w.Target;
            return pref >= 0 && l.Contains(pref) ? pref : l[0];
        }

        public static int DaysAtWar(Simulation sim, WarState w) { return (int)(sim.State.Tick - w.StartTick); }

        // ------------------------------------------------------------------ cost
        /// <summary>Share (Fx 0..1) of a region held by the countries of `holders`: tiles count 1, the city tile WarCostCityTileWeight.</summary>
        public static long OccupiedShare(Simulation sim, int regionIndex, List<int> holders)
        {
            var s = sim.State; var r = s.Regions[regionIndex];
            long cityW = Fx.FromDouble(sim.Db.Rules.WarCostCityTileWeight); long total = 0, held = 0;
            foreach (int t in r.Tiles)
            {
                long w = t == r.CityTile ? cityW : Fx.One;
                total += w;
                if (holders.Contains(s.Tiles[t].Controller)) held += w;
            }
            return total == 0 ? 0 : Fx.Div(held, total);
        }

        /// <summary>Price of a region in war score (Fx) for the winner side `winners`: base + development + population (millions) + big city + capital, times the occupation factor.</summary>
        public static long RegionCost(Simulation sim, int regionIndex, List<int> winners)
        {
            var s = sim.State; var rules = sim.Db.Rules; var r = s.Regions[regionIndex];
            long cost = Fx.FromDouble(rules.WarCostBase) + Fx.FromDouble(rules.WarCostPerDev) * r.Development
                + Fx.Mul(Fx.FromDouble(rules.WarCostPerMillionPop), r.Population * Fx.One / 1000000);
            if (r.BigCity) cost += Fx.FromDouble(rules.WarCostBigCity);
            if (r.Owner >= 0 && s.Countries[r.Owner].CapitalRegion == regionIndex) cost += Fx.FromDouble(rules.WarCostCapital);
            long share = OccupiedShare(sim, regionIndex, winners);
            long notOcc = Fx.FromDouble(rules.WarCostNotOccupiedMult), occ = Fx.FromDouble(rules.WarCostOccupiedMult);
            long mult = notOcc + Fx.Mul(occ - notOcc, share);
            return Fx.Mul(cost, mult);
        }

        public static long TotalCost(Simulation sim, List<int> regions, List<int> winners)
        {
            long total = 0;
            foreach (int ri in regions) total += RegionCost(sim, ri, winners);
            return total;
        }

        /// <summary>Tiles held by one side that belong to the other side (what the war has actually taken).</summary>
        public static int OccupiedTiles(Simulation sim, WarState w, bool byAttackers)
        {
            var s = sim.State; int n = 0;
            var holders = Side(w, byAttackers); var owners = Side(w, !byAttackers);
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                int o = s.Tiles[t].Owner, c = s.Tiles[t].Controller;
                if (o >= 0 && c >= 0 && o != c && owners.Contains(o) && holders.Contains(c)) n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ validation and execution
        /// <summary>Error key or null. `issuer` must be in the war; its side is the winner side; `regions` are regions owned by the other side.</summary>
        public static string Validate(Simulation sim, int issuer, int warId, List<int> regions)
        {
            var s = sim.State;
            var w = FindWar(sim, warId);
            if (w == null) return "unknown_war";
            int side = WarScore.SideOf(w, issuer);
            if (side == 0) return "not_in_war";
            bool att = side == 1;
            var winners = Side(w, att); var losers = Side(w, !att);
            var seen = new HashSet<int>(); var perOwner = new Dictionary<int, int>();
            if (regions == null) regions = new List<int>();
            foreach (int ri in regions)
            {
                if (ri < 0 || ri >= s.Regions.Count) return "bad_region";
                if (!seen.Add(ri)) return "duplicate_region";
                int owner = s.Regions[ri].Owner;
                if (owner < 0 || !losers.Contains(owner)) return "not_enemy_region";
                int k; perOwner.TryGetValue(owner, out k); perOwner[owner] = k + 1;
            }
            foreach (int l in losers)
            {
                int have = 0; foreach (var r in s.Regions) if (r.Owner == l) have++;
                int k; perOwner.TryGetValue(l, out k);
                if (k > 0 && have - k < 1) return "leaves_nothing";     // the loser keeps at least one region (unless it capitulates)
            }
            if (TotalCost(sim, regions, winners) > Legacy.DealScore(sim, issuer, WarScore.Of(w, att))) return "score_too_low";   // a Peacemaker spends less of its score
            return null;
        }

        /// <summary>Who gets a demanded region: the winner-side member that holds its city, else the one holding most of its tiles, else the issuer.</summary>
        public static int Recipient(Simulation sim, WarState w, int regionIndex, bool winnersAreAttackers, int issuer)
        {
            var s = sim.State; var r = s.Regions[regionIndex]; var winners = Side(w, winnersAreAttackers);
            if (r.CityTile >= 0 && winners.Contains(s.Tiles[r.CityTile].Controller)) return s.Tiles[r.CityTile].Controller;
            int best = issuer, bestN = 0;
            foreach (int m in winners)
            {
                int n = 0; foreach (int t in r.Tiles) if (s.Tiles[t].Controller == m) n++;
                if (n > bestN) { bestN = n; best = m; }
            }
            return best;
        }

        /// <summary>Carries a validated deal out: transfers the regions (ascending region index), then ends the war for everybody.</summary>
        public static void Execute(Simulation sim, int issuer, int warId, List<int> regions)
        {
            var w = FindWar(sim, warId);
            bool att = WarScore.SideOf(w, issuer) == 1;
            var sorted = new List<int>(regions); sorted.Sort();
            var owners = new List<int>(); foreach (int ri in sorted) owners.Add(Recipient(sim, w, ri, att, issuer));   // decided before anything moves
            var losers = new List<int>(Side(w, !att));
            for (int i = 0; i < sorted.Count; i++) DiplomacySystem.TransferRegion(sim, sorted[i], owners[i]);
            EndWar(sim, w, issuer, losers.Count > 0 ? losers[0] : -1, "deal");
        }

        /// <summary>Ends a war for all its members: what is still occupied goes back to its owner, armies on the other side's land go home, battles between the sides stop, the pairs get a truce.</summary>
        public static void EndWar(Simulation sim, WarState w, int a, int b, string how)
        {
            var s = sim.State;
            var attackers = new List<int>(w.Attackers); var defenders = new List<int>(w.Defenders);
            if (how == "deal") Cycles.OnDeal(sim, attackers, defenders, a);
            s.Wars.Remove(w);
            sim.Cache.FrontsDirty = true; sim.Cache.InvalidateNetwork();
            foreach (int x in attackers) foreach (int y in defenders) sim.SetTruce(x, y);

            for (int t = 0; t < s.Tiles.Length; t++)
            {
                int o = s.Tiles[t].Owner, c = s.Tiles[t].Controller;
                if (o < 0 || c < 0 || o == c) continue;
                bool opposite = (attackers.Contains(o) && defenders.Contains(c)) || (defenders.Contains(o) && attackers.Contains(c));
                if (opposite && !sim.AtWar(o, c)) sim.SetController(t, o);
            }
            foreach (var u in s.Units)
            {
                int owner = s.Tiles[u.Tile].Owner;
                bool opposite = (attackers.Contains(u.Owner) && defenders.Contains(owner)) || (defenders.Contains(u.Owner) && attackers.Contains(owner));
                if (!opposite || sim.AtWar(u.Owner, owner)) continue;
                var home = s.Countries[u.Owner].CapitalRegion;
                if (home >= 0) { u.Path.Clear(); sim.Cache.MoveUnit(u, s.Regions[home].CityTile); }
            }
            for (int i = s.Battles.Count - 1; i >= 0; i--)
            {
                var bt = s.Battles[i];
                bool opposite = (attackers.Contains(bt.AttackerOwner) && defenders.Contains(bt.DefenderOwner)) || (defenders.Contains(bt.AttackerOwner) && attackers.Contains(bt.DefenderOwner));
                if (!opposite || sim.AtWar(bt.AttackerOwner, bt.DefenderOwner)) continue;
                foreach (int id in bt.Attackers) { UnitState u; if (sim.Cache.UnitById.TryGetValue(id, out u)) u.BattleId = 0; }
                s.Battles.RemoveAt(i);
            }
            sim.Cache.FrontsDirty = true; sim.Cache.InvalidateNetwork();
            sim.Emit(SimEventType.PeaceMade, a, b, how);
            sim.Debug("war#" + w.Id + " ends (" + how + ") scores " + Fx.Format(w.AttackerScore, 0) + ":" + Fx.Format(w.DefenderScore, 0));
        }

        // ------------------------------------------------------------------ AI: exhaustion, demands, acceptance
        /// <summary>War exhaustion of a side (Fx, 1.0 = ready to quit): days at war / AiExhaustionDays + share of its own tiles held by the enemy x AiExhaustionOccupied + score deficit / AiExhaustionScore.</summary>
        public static long Exhaustion(Simulation sim, WarState w, bool attackers)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            var own = Side(w, attackers); var enemy = Side(w, !attackers);
            int total = 0, lost = 0;
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                int o = s.Tiles[t].Owner; if (o < 0 || !own.Contains(o)) continue;
                total++;
                int c = s.Tiles[t].Controller; if (c >= 0 && enemy.Contains(c)) lost++;
            }
            long time = DaysAtWar(sim, w) * Fx.One / rules.AiExhaustionDays;
            long occupied = total == 0 ? 0 : Fx.Mul(Fx.Div(lost, total), Fx.FromDouble(rules.AiExhaustionOccupied));
            long deficit = WarScore.Of(w, !attackers) - WarScore.Of(w, attackers);
            long score = deficit > 0 ? Fx.Div(deficit, Fx.FromDouble(rules.AiExhaustionScore)) : 0;
            return time + occupied + score;
        }

        /// <summary>The regions the AI winner (an attacker with a recorded war goal) asks for: its war goals in order, as many as its score pays and the losers can spare.</summary>
        public static List<int> AiDemands(Simulation sim, WarState w, int issuer)
        {
            var s = sim.State; var demands = new List<int>();
            bool att = WarScore.SideOf(w, issuer) == 1; if (!att) return demands;
            var winners = Side(w, true); var losers = Side(w, false);
            long left = Legacy.DealScore(sim, issuer, WarScore.Of(w, true));
            foreach (int gi in w.Goals)
            {
                if (gi < 0 || gi >= s.Regions.Count || s.Regions[gi].Owner < 0 || !losers.Contains(s.Regions[gi].Owner)) continue;
                long c = RegionCost(sim, gi, winners);
                if (c > left) continue;
                if (demands.Count >= sim.Db.Rules.AiDealMaxRegions) break;
                var trial = new List<int>(demands); trial.Add(gi);
                if (Validate(sim, issuer, w.Id, trial) != null) continue;      // would leave a loser with nothing
                demands.Add(gi); left -= c;
            }
            return demands;
        }

        /// <summary>The losing AI accepts when it is exhausted, or when the deal asks for less than it is about to lose anyway (the worth of its regions the winners already hold at least half of).</summary>
        public static bool LoserAccepts(Simulation sim, WarState w, bool winnersAreAttackers, List<int> demands)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            if (Exhaustion(sim, w, !winnersAreAttackers) >= Fx.FromDouble(rules.AiAcceptExhaustion)) return true;
            var winners = Side(w, winnersAreAttackers); var losers = Side(w, !winnersAreAttackers);
            long cost = TotalCost(sim, demands, winners), atRisk = 0;
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                if (s.Regions[ri].Owner < 0 || !losers.Contains(s.Regions[ri].Owner)) continue;
                if (OccupiedShare(sim, ri, winners) >= Fx.One / 2) atRisk += RegionCost(sim, ri, winners);
            }
            return atRisk >= cost;
        }

        /// <summary>
        /// One think of an AI war leader (AISystem.ThinkDiplomacy): the attacking leader with a war goal asks for it once its score pays for at least one goal region and it is ahead.
        /// Never against a side with a human in it (the player decides about peace with the player). Returns true when a deal was made.
        /// </summary>
        public static bool AiTryDeal(Simulation sim, CountryState c, WarState w)
        {
            if (!w.Attackers.Contains(c.Index) || Leader(w, true) != c.Index) return false;
            foreach (int e in w.Defenders) if (!sim.State.Countries[e].IsAI) return false;
            if (DaysAtWar(sim, w) < sim.Db.Rules.AiPeaceMinDays || w.AttackerScore <= w.DefenderScore) return false;
            var demands = AiDemands(sim, w, c.Index);
            if (demands.Count == 0 || !LoserAccepts(sim, w, true, demands)) return false;
            return sim.ExecuteNow(new PeaceDealCommand { CountryIndex = c.Index, War = w.Id, Regions = demands }) == null;
        }
    }
}
