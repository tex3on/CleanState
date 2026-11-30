using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// War score (WarState.AttackerScore / DefenderScore, Fx). A side earns points every day for each enemy tile it has held for at least
    /// Rules.WarScoreOccupyDays (weighted by the development of the tile's region; a region city counts WarScoreCityMult times, the enemy capital
    /// WarScoreCapitalMult times) and WarScoreKill for every enemy division destroyed in battle; it loses WarScoreLoss for each of its own divisions
    /// destroyed. Never below 0. Rates are in rules.json (Tools/gen_data.py). The score is what a peace deal can be paid with (PeaceDeal.cs).
    /// </summary>
    public static class WarScore
    {
        /// <summary>1 = attackers, 2 = defenders, 0 = not in the war.</summary>
        public static int SideOf(WarState w, int country)
        {
            if (w.Attackers.Contains(country)) return 1;
            if (w.Defenders.Contains(country)) return 2;
            return 0;
        }

        public static long Of(WarState w, bool attackers) { return attackers ? w.AttackerScore : w.DefenderScore; }

        public static void Add(WarState w, bool attackers, long delta)
        {
            if (attackers) { w.AttackerScore += delta; if (w.AttackerScore < 0) w.AttackerScore = 0; }
            else { w.DefenderScore += delta; if (w.DefenderScore < 0) w.DefenderScore = 0; }
        }

        /// <summary>A division of `victim` was destroyed. Every war it fights in: its side loses WarScoreLoss; if `killer` (the destroyer, -1 = none) fights on the other side, that side gets WarScoreKill.</summary>
        public static void OnLoss(Simulation sim, int victim, int killer)
        {
            if (sim.State.Wars.Count == 0) return;
            long loss = Fx.FromDouble(sim.Db.Rules.WarScoreLoss), kill = Fx.FromDouble(sim.Db.Rules.WarScoreKill);
            foreach (var w in sim.State.Wars)
            {
                int sv = SideOf(w, victim);
                if (sv == 0) continue;
                Add(w, sv == 1, -loss);
                if (killer >= 0 && SideOf(w, killer) == 3 - sv) Add(w, sv != 1, kill);
            }
        }

        /// <summary>Points per day one occupied tile is worth to its occupier (before the occupation delay): rate x (1 + dev weight x development), x city / capital multiplier.</summary>
        public static long TileValue(Simulation sim, int tile)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            int ri = s.Tiles[tile].Region; int dev = 0; long mult = Fx.One;
            if (ri >= 0)
            {
                var r = s.Regions[ri]; dev = r.Development;
                if (r.CityTile == tile)
                {
                    bool capital = false;
                    int owner = s.Tiles[tile].Owner;
                    if (owner >= 0 && s.Countries[owner].CapitalRegion == ri) capital = true;
                    mult = Fx.FromDouble(capital ? rules.WarScoreCapitalMult : rules.WarScoreCityMult);
                }
            }
            long perTile = Fx.Mul(Fx.FromDouble(rules.WarScoreTileRate), Fx.One + Fx.FromDouble(rules.WarScoreDevWeight) * dev);
            return Fx.Mul(perTile, mult);
        }
    }

    /// <summary>Daily: adds the occupation points of every war (tiles of one side held by the other side for WarScoreOccupyDays).</summary>
    public sealed class WarScoreSystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State;
            if (s.Wars.Count == 0) return;
            int occupyDays = sim.Db.Rules.WarScoreOccupyDays; int nc = s.Countries.Count;
            foreach (var w in s.Wars)
            {
                var side = new int[nc];
                foreach (int a in w.Attackers) side[a] = 1;
                foreach (int d in w.Defenders) if (side[d] == 0) side[d] = 2;
                long att = 0, def = 0;
                for (int t = 0; t < s.Tiles.Length; t++)
                {
                    int o = s.Tiles[t].Owner, c = s.Tiles[t].Controller;
                    if (o < 0 || c < 0 || o == c) continue;
                    int so = side[o], sc = side[c];
                    if (so == 0 || sc == 0 || so == sc) continue;
                    if (s.Tick - s.Tiles[t].ControlSince < occupyDays) continue;
                    long v = WarScore.TileValue(sim, t);
                    if (sc == 1) att += v; else def += v;
                }
                if (att > 0) WarScore.Add(w, true, att);
                if (def > 0) WarScore.Add(w, false, def);
            }
        }
    }
}
