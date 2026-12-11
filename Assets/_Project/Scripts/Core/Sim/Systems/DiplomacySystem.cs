using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Wars, peace and capitulation. A country that holds none of its own region cities capitulates:
    /// the occupiers annex the regions they hold, its army is disbanded.
    /// </summary>
    public sealed class DiplomacySystem : ISimSystem
    {
        public void Tick(Simulation sim)
        {
            var s = sim.State;
            if (s.Tick % 7 != 0) return;

            WarCoalitions.Step(sim);   // allies that waited outside the war may join now

            foreach (var c in s.Countries)
            {
                if (!c.Alive || !sim.IsAtAnyWar(c.Index)) continue;
                int own = 0, held = 0;
                foreach (var r in s.Regions)
                {
                    if (r.Owner != c.Index) continue;
                    own++;
                    if (r.Controller == c.Index) held++;
                }
                if (own > 0 && held == 0) { Capitulate(sim, c, -1); continue; }
                int occupier = CapitalOccupier(sim, c);
                if (occupier >= 0) Capitulate(sim, c, occupier);
            }

            // end wars where one side has nobody left
            for (int i = s.Wars.Count - 1; i >= 0; i--)
            {
                var w = s.Wars[i];
                if (w.Attackers.RemoveAll(x => !s.Countries[x].Alive) + w.Defenders.RemoveAll(x => !s.Countries[x].Alive) > 0) sim.Cache.FrontsDirty = true;
                if (w.Attackers.Count == 0 || w.Defenders.Count == 0)
                {
                    s.Wars.RemoveAt(i); sim.Cache.InvalidateNetwork();
                    Cycles.OnWarOver(sim, w.Attackers.Count > 0 ? w.Attackers : w.Defenders);
                    sim.Emit(SimEventType.PeaceMade, w.Attackers.Count > 0 ? w.Attackers[0] : -1, w.Defenders.Count > 0 ? w.Defenders[0] : -1, "war_over");
                }
            }
        }

        /// <summary>
        /// A country whose capital city tile an enemy at war with it has held for WarCapitulationDays, while enemies at war with it hold more than WarCapitulationShare
        /// of its tiles, is defeated. Returns the occupier of the capital (the country that takes what it still holds) or -1.
        /// </summary>
        public static int CapitalOccupier(Simulation sim, CountryState c)
        {
            var s = sim.State; var rules = sim.Db.Rules;
            if (c.CapitalRegion < 0) return -1;
            int tile = s.Regions[c.CapitalRegion].CityTile; if (tile < 0) return -1;
            int ctrl = s.Tiles[tile].Controller;
            if (ctrl < 0 || ctrl == c.Index || !sim.AtWar(c.Index, ctrl)) return -1;
            if (s.Tick - s.Tiles[tile].ControlSince < rules.WarCapitulationDays) return -1;
            int total = 0, held = 0;
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                if (s.Tiles[t].Owner != c.Index) continue;
                total++;
                int k = s.Tiles[t].Controller;
                if (k >= 0 && k != c.Index && sim.AtWar(c.Index, k)) held++;
            }
            return total > 0 && (long)held * Fx.One > (long)total * Fx.FromDouble(rules.WarCapitulationShare) ? ctrl : -1;
        }

        /// <summary>Defeat: every region goes to the country that holds its city (or to `fallback`, the occupier of the capital, when nobody does), the army is disbanded, the country is dead.</summary>
        public static void Capitulate(Simulation sim, CountryState c, int fallback)
        {
            var s = sim.State;
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                var r = s.Regions[ri];
                if (r.Owner != c.Index) continue;
                int newOwner = r.Controller >= 0 && r.Controller != c.Index ? r.Controller : fallback;
                TransferRegion(sim, ri, newOwner);
            }
            for (int i = s.Units.Count - 1; i >= 0; i--) if (s.Units[i].Owner == c.Index) sim.DestroyUnit(s.Units[i]);
            c.Alive = false;
            c.Construction.Clear(); c.Recruitment.Clear();
            for (int i = s.SupplyPoints.Count - 1; i >= 0; i--) if (s.SupplyPoints[i].Owner == c.Index) sim.RemoveSupplyPoint(s.SupplyPoints[i], "defeated");
            Cycles.OnCapitulation(sim, c.Index);
            sim.Emit(SimEventType.CountryDefeated, c.Index, -1, c.Tag);
        }

        /// <summary>
        /// A region changes owner as a whole: owner and controller of every tile, the city; buildings and people stay with the land. The old owner loses its queued
        /// buildings and recruits there and its supply points on the tiles (a new capital is chosen if it was the capital); the siege is over; the new owner gets
        /// WarAnnexUnrestDays of unrest. Fronts, supply networks and the map refresh (dirty flags + RegionOwnerChanged).
        /// </summary>
        public static void TransferRegion(Simulation sim, int regionIndex, int newOwner)
        {
            var s = sim.State;
            var r = s.Regions[regionIndex];
            int old = r.Owner;
            // the hubs of the region go with it (a finished one works for the new owner, one under construction is lost); before the tiles move so the log says "annexed"
            for (int i = s.SupplyPoints.Count - 1; i >= 0; i--)
            {
                var sp = s.SupplyPoints[i];
                if (s.Tiles[sp.Tile].Region != regionIndex || sp.Owner == newOwner) continue;
                if (sp.DaysLeft > 0 || newOwner < 0) sim.RemoveSupplyPoint(sp, "annexed"); else sim.TransferSupplyPoint(sp, newOwner, "annexed");
            }
            r.Owner = newOwner;
            foreach (int t in r.Tiles)
            {
                s.Tiles[t].Owner = newOwner;
                sim.SetController(t, newOwner);
            }
            r.Controller = newOwner;
            r.SiegeProgress = 0; r.SiegeBy = -1;
            if (old >= 0 && old != newOwner)
            {
                var oc = s.Countries[old];
                oc.Construction.RemoveAll(item => item.Region == regionIndex);
                oc.Recruitment.RemoveAll(item => item.Region == regionIndex);
                if (oc.CapitalRegion == regionIndex) oc.CapitalRegion = BestCapital(sim, old);
                if (newOwner >= 0) r.UnrestDays = sim.Db.Rules.WarAnnexUnrestDays;
            }
            sim.Cache.FrontsDirty = true; sim.Cache.InvalidateNetwork();
            Cycles.OnRegionTransferred(sim, old, newOwner);
            sim.Emit(SimEventType.RegionOwnerChanged, newOwner, regionIndex, r.Id);
        }

        /// <summary>The most populous region a country still owns (ties: lowest index), -1 when it owns none.</summary>
        public static int BestCapital(Simulation sim, int country)
        {
            int best = -1; long pop = -1;
            for (int ri = 0; ri < sim.State.Regions.Count; ri++)
            {
                var r = sim.State.Regions[ri];
                if (r.Owner == country && r.Population > pop) { pop = r.Population; best = ri; }
            }
            return best;
        }

        /// <summary>White peace between two countries: occupied hexes go back to their owners.</summary>
        public static void WhitePeace(Simulation sim, int a, int b)
        {
            var s = sim.State;
            for (int i = s.Wars.Count - 1; i >= 0; i--)
            {
                var w = s.Wars[i];
                bool aAtt = w.Attackers.Contains(a), bAtt = w.Attackers.Contains(b);
                bool aDef = w.Defenders.Contains(a), bDef = w.Defenders.Contains(b);
                if (!((aAtt && bDef) || (bAtt && aDef))) continue;
                // the two leave the war; if a side becomes empty the war ends
                w.Attackers.Remove(aAtt ? a : b);
                w.Defenders.Remove(aDef ? a : b);
                sim.Cache.FrontsDirty = true; sim.Cache.InvalidateNetwork();
                if (w.Attackers.Count == 0 || w.Defenders.Count == 0) s.Wars.RemoveAt(i);
            }
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                var tile = s.Tiles[t];
                if ((tile.Owner == a && tile.Controller == b) || (tile.Owner == b && tile.Controller == a)) sim.SetController(t, tile.Owner);
            }
            // armies standing on the other side's land go home
            foreach (var u in s.Units)
            {
                int owner = s.Tiles[u.Tile].Owner;
                if ((u.Owner == a && owner == b) || (u.Owner == b && owner == a))
                {
                    var home = s.Countries[u.Owner].CapitalRegion;
                    if (home >= 0) { u.Path.Clear(); sim.Cache.MoveUnit(u, s.Regions[home].CityTile); }
                }
            }
            for (int i = s.Battles.Count - 1; i >= 0; i--)
            {
                var bt = s.Battles[i];
                if ((bt.AttackerOwner == a && bt.DefenderOwner == b) || (bt.AttackerOwner == b && bt.DefenderOwner == a))
                {
                    foreach (int id in bt.Attackers) { UnitState u; if (sim.Cache.UnitById.TryGetValue(id, out u)) u.BattleId = 0; }
                    s.Battles.RemoveAt(i);
                }
            }
            sim.AddRelation(a, b, 20);
            sim.SetTruce(a, b);
            Cycles.OnWhitePeace(sim, a, b);
            sim.Emit(SimEventType.PeaceMade, a, b, "white_peace");
        }

        /// <summary>Share of own region cities a country still holds (1.0 = all). Used by AI to judge a war.</summary>
        public static long HeldShare(Simulation sim, int country)
        {
            int own = 0, held = 0;
            foreach (var r in sim.State.Regions) { if (r.Owner != country) continue; own++; if (r.Controller == country) held++; }
            return own == 0 ? 0 : held * Fx.One / own;
        }

        public static List<int> Neighbors(Simulation sim, int country)
        {
            var result = new List<int>();
            var s = sim.State;
            for (int t = 0; t < s.Tiles.Length; t++)
            {
                if (s.Tiles[t].Owner != country) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(t, d);
                    if (nb < 0) continue;
                    int o = s.Tiles[nb].Owner;
                    if (o >= 0 && o != country && !result.Contains(o)) result.Add(o);
                }
            }
            return result;
        }
    }
}
