using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// MVP AI. Each AI country "thinks" every AiThinkIntervalDays (staggered by index so the cost is spread)
    /// and issues the same commands a player would. Military orders are reissued every 2 days during war.
    /// Replace piece by piece later (utility AI, front lines, strategic goals).
    /// </summary>
    public sealed class AISystem : ISimSystem
    {
        static readonly string[] EconomyPriority = { "civilian_industry", "military_industry", "market", "university", "farm" };

        public void Tick(Simulation sim)
        {
            var s = sim.State;
            int interval = sim.Db.Rules.AiThinkIntervalDays;
            foreach (var c in s.Countries)
            {
                if (!c.IsAI || !c.Alive) continue;
                if ((s.Tick + c.Index) % interval == 0) ThinkEconomy(sim, c);
                if (sim.IsAtAnyWar(c.Index) && (s.Tick + c.Index) % 2 == 0) ThinkWar(sim, c);
                if ((s.Tick + c.Index) % 30 == 0) ThinkDiplomacy(sim, c);
            }
        }

        // ------------------------------------------------------------------ economy, research, focus, army size
        void ThinkEconomy(Simulation sim, CountryState c)
        {
            var db = sim.Db; var s = sim.State;

            // research: fill free slots with the cheapest available tech of the lowest era
            int used = 0; foreach (var slot in c.Research) if (slot.Tech != null) used++;
            while (used < c.ResearchSlots)
            {
                TechDef best = null;
                foreach (var t in db.Techs)
                    if (ResearchSystem.CanResearch(sim, c, t) && (best == null || t.Era < best.Era || (t.Era == best.Era && t.CostFx < best.CostFx))) best = t;
                if (best == null) break;
                sim.ExecuteNow(new StartResearchCommand { CountryIndex = c.Index, Tech = best.Id });
                used++;
            }

            // focus: random available
            if (c.CurrentFocus == null)
            {
                var tree = db.FocusTreeFor(c.Tag, c.FocusTree);
                if (tree != null)
                {
                    var options = new List<FocusDef>();
                    foreach (var f in tree.Focuses) if (FocusSystem.CanTake(sim, c, f)) options.Add(f);
                    if (options.Count > 0) sim.ExecuteNow(new StartFocusCommand { CountryIndex = c.Index, Focus = options[s.Rng.Range(0, options.Count)].Id });
                }
            }

            sim.ExecuteNow(new AdvanceEraCommand { CountryIndex = c.Index });

            // laws: mobilize for war, relax in peace (only when political power allows)
            bool war = sim.IsAtAnyWar(c.Index);
            sim.ExecuteNow(new SetLawCommand { CountryIndex = c.Index, Law = war ? "war_economy" : "partial_mobilization" });
            sim.ExecuteNow(new SetLawCommand { CountryIndex = c.Index, Law = war ? "extensive_conscription" : "limited_conscription" });

            // at war the front comes first: supply points are bought before the building queue can spend the money
            // (balance report P4: a border region stayed without a point for 35-56 days while the queue ate the budget)
            if (war) ThinkSupplyPoints(sim, c);

            // construction: keep 3 items queued
            int guard = 0;
            while (c.Construction.Count < 3 && guard++ < 6)
            {
                string building = c.FoodBalance < 0 ? "farm" : EconomyPriority[s.Rng.Range(0, EconomyPriority.Length)];
                int region = BestRegionFor(sim, c, building);
                if (region < 0) break;
                sim.ExecuteNow(new BuildCommand { CountryIndex = c.Index, Region = region, Building = building });
            }

            ThinkArmy(sim, c);

            // army size target grows with territory, doubles at war
            int regions = 0; foreach (var r in s.Regions) if (r.Owner == c.Index) regions++;
            int target = 2 + regions / 2;
            if (sim.IsAtAnyWar(c.Index)) target *= 2;
            int units = c.Recruitment.Count; foreach (var u in s.Units) if (u.Owner == c.Index) units++;
            if (units < target && c.Recruitment.Count < 3 && c.CapitalRegion >= 0)
            {
                Divisions.EnsureDefaults(sim, c);   // picks up newly unlocked battalions
                int tpl = Divisions.BestTemplate(sim, c, (int)(s.Tick / 7));
                if (tpl >= 0) sim.ExecuteNow(new RecruitCommand { CountryIndex = c.Index, Region = c.CapitalRegion, Template = tpl });
            }

            // peacetime: spread idle units to border hexes
            // Only to border tiles that are inside the supply range (balance report P6: divisions starved to death on unsupplied border
            // tiles in peacetime) and that still have room counting the divisions already walking there (P3: several divisions picked the
            // same empty tile and the extra ones waited for it for hundreds of days).
            if (!sim.IsAtAnyWar(c.Index))
            {
                var reserved = new Dictionary<int, int>();
                foreach (var u in s.Units)
                    if (u.Owner == c.Index && u.Path.Count > 0) { int end = u.Path[u.Path.Count - 1]; int n; reserved.TryGetValue(end, out n); reserved[end] = n + 1; }
                foreach (var u in s.Units)
                {
                    if (u.Owner != c.Index || u.Path.Count > 0) continue;
                    // stay when on a supplied border tile and within its soft stack limit (the divisions beyond the limit move on)
                    if (IsBorder(sim, c.Index, u.Tile) && sim.Cache.IsSupplied(c.Index, u.Tile) && sim.Cache.UnitsAt(u.Tile).IndexOf(u) < sim.StackSoft(u.Tile)) continue;
                    var path = sim.Paths.FindNearest(c.Index, u.Tile, t =>
                    {
                        if (s.Tiles[t].Controller != c.Index || !IsBorder(sim, c.Index, t) || !sim.Cache.IsSupplied(c.Index, t)) return false;
                        int n; reserved.TryGetValue(t, out n);
                        return sim.Cache.UnitsAt(t).Count + n < sim.StackSoft(t);
                    }, 25);
                    if (path != null && path.Count > 0)
                    {
                        u.Path = path;
                        int end = path[path.Count - 1]; int n; reserved.TryGetValue(end, out n); reserved[end] = n + 1;
                    }
                }
            }
        }

        /// <summary>
        /// Minimal army management (every think): all divisions go into one army group, the best free commander leads it, and damaged
        /// divisions get the reinforcement priority while the manpower pool can afford it (switched off again when it cannot).
        /// No training logic. Goes through the same commands as a player.
        /// </summary>
        static void ThinkArmy(Simulation sim, CountryState c)
        {
            var s = sim.State;
            bool any = false;
            foreach (var u in s.Units) if (u.Owner == c.Index) { any = true; break; }
            if (!any) return;
            if (c.Groups.Count == 0) { sim.ExecuteNow(new CreateGroupCommand { CountryIndex = c.Index, Name = "Army 1" }); if (c.Groups.Count == 0) return; }
            int army = c.Groups[0].Id;

            var loose = new List<int>(); var on = new List<int>(); var off = new List<int>();
            foreach (var u in s.Units)
            {
                if (u.Owner != c.Index) continue;
                if (u.Group == 0) loose.Add(u.Id);
                var st = Divisions.StatsOf(sim, u);
                bool affordable = c.Manpower > (long)st.Manpower * 3;
                if (!u.Reinforce && affordable && u.Strength * 10 < st.MaxStrength * 9) on.Add(u.Id);
                else if (u.Reinforce && !affordable) off.Add(u.Id);
            }
            if (loose.Count > 0) sim.ExecuteNow(new AssignGroupCommand { CountryIndex = c.Index, GroupId = army, UnitIds = loose });
            if (Commanders.OfArmy(c, army) == null)
            {
                var best = Commanders.BestFree(c);
                if (best != null) sim.ExecuteNow(new AssignCommanderCommand { CountryIndex = c.Index, Commander = best.Id, Army = army });
            }
            if (on.Count > 0) sim.ExecuteNow(new ReinforceCommand { CountryIndex = c.Index, UnitIds = on, On = true });
            if (off.Count > 0) sim.ExecuteNow(new ReinforceCommand { CountryIndex = c.Index, UnitIds = off, On = false });
        }

        /// <summary>At war: one supply point on the city tile of every own border region (a region with a tile next to an enemy-held tile), only while money >= 2 x cost.</summary>
        static void ThinkSupplyPoints(Simulation sim, CountryState c)
        {
            var s = sim.State;
            long reserve = SupplyPointSystem.CostMoney(sim) * 2;
            for (int ri = 0; ri < s.Regions.Count; ri++)
            {
                if (c.Money < reserve) return;
                var r = s.Regions[ri];
                if (r.Owner != c.Index || r.Controller != c.Index || r.CityTile < 0 || !IsWarBorderRegion(sim, c.Index, r)) continue;
                sim.ExecuteNow(new BuildSupplyPointCommand { CountryIndex = c.Index, Tile = r.CityTile });   // validation rejects duplicates and limits
            }
        }

        public static bool IsWarBorderRegion(Simulation sim, int country, RegionState r)
        {
            foreach (int t in r.Tiles)
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = sim.Graph.Neighbor(t, d);
                    if (nb >= 0 && sim.State.Tiles[nb].Controller >= 0 && sim.AtWar(country, sim.State.Tiles[nb].Controller)) return true;
                }
            return false;
        }

        static int BestRegionFor(Simulation sim, CountryState c, string building)
        {
            var cmd = new BuildCommand { CountryIndex = c.Index, Building = building };
            int best = -1; long bestScore = long.MinValue;
            for (int i = 0; i < sim.State.Regions.Count; i++)
            {
                var r = sim.State.Regions[i];
                if (r.Owner != c.Index) continue;
                cmd.Region = i;
                if (cmd.Validate(sim) != null) continue;
                long score = r.Population / 1000 - r.BuildingCount(building) * 200 + (i == c.CapitalRegion ? 100 : 0);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        static bool IsBorder(Simulation sim, int country, int tile)
        {
            for (int d = 0; d < TileGraph.MaxDegree; d++)
            {
                int nb = sim.Graph.Neighbor(tile, d);
                if (nb < 0) continue;
                int ctrl = sim.State.Tiles[nb].Controller;
                if (ctrl >= 0 && ctrl != country) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ war
        void ThinkWar(Simulation sim, CountryState c)
        {
            var s = sim.State;
            FrontSystem.AutoPlan(sim, c);   // directions, hold/attack modes, main operation; FrontSystem moves the divisions
            foreach (var u in s.Units)
            {
                // divisions without a direction (no border, or all pinned) fall back to "go for the nearest enemy city"
                if (u.Owner != c.Index || u.Path.Count > 0 || u.BattleId != 0 || u.Direction != 0 || u.Pinned || u.Retreating) continue;
                var stats = Divisions.StatsOf(sim, u);
                bool healthy = u.Organization * 2 >= stats.MaxOrganization && u.Strength * 2 >= stats.MaxStrength;

                List<int> path;
                if (healthy && u.RetreatCooldown == 0)   // right after a retreat: no attack orders (Retreat.cs)
                {
                    // attack: nearest hex controlled by an enemy (prefer region cities: they decide capitulation)
                    path = Advance.LegalPath(sim, u, t =>
                    {
                        int ctrl = s.Tiles[t].Controller;
                        if (ctrl < 0 || !sim.AtWar(c.Index, ctrl)) return false;
                        int reg = s.Tiles[t].Region;
                        return reg >= 0 && (s.Regions[reg].CityTile == t || s.Rng.Chance(150));
                    }, 30);
                }
                else
                {
                    // recover: step back to the nearest supplied own hex without enemies around
                    path = Advance.SafePath(sim, u, t => s.Tiles[t].Controller == c.Index && sim.Cache.IsSupplied(c.Index, t) && !IsBorder(sim, c.Index, t), 12);
                }
                if (path != null && path.Count > 0) u.Path = path;
            }
        }

        // ------------------------------------------------------------------ diplomacy
        void ThinkDiplomacy(Simulation sim, CountryState c)
        {
            var s = sim.State;
            // make peace when losing or exhausted
            foreach (var w in s.Wars.ToArray())
            {
                bool att = w.Attackers.Contains(c.Index), def = w.Defenders.Contains(c.Index);
                if (!att && !def) continue;
                var enemies = att ? w.Defenders : w.Attackers;
                foreach (int e in enemies.ToArray())
                    if (WouldAcceptPeace(sim, c.Index, e) && (!s.Countries[e].IsAI || WouldAcceptPeace(sim, e, c.Index)))
                    {
                        if (!s.Countries[e].IsAI) continue; // the player decides about peace with the player
                        DiplomacySystem.WhitePeace(sim, c.Index, e);
                    }
            }

            // start a war: rarely, only against a weaker neighbor we dislike, never more than one war at a time
            if (sim.IsAtAnyWar(c.Index) || c.Minor) return;
            var neighbors = DiplomacySystem.Neighbors(sim, c.Index);
            int myArmy = ArmyPower(sim, c.Index);
            foreach (int n in neighbors)
            {
                if (!s.Countries[n].Alive || sim.Allied(c.Index, n)) continue;
                if (sim.Relation(c.Index, n) > -20) continue;
                if (ArmyPower(sim, n) * 3 > myArmy * 2) continue; // need 1.5x
                // no dog-piling (balance report P1): DeclareWar drags in every ally, so a 4-country bloc declaring on one country
                // put 4 enemies on it at once, silently. The AI does not start a war whose attacking side is bigger than the cap.
                if (AttackerSide(sim, c.Index, n) > sim.Db.Rules.AiMaxWarSide) continue;
                if (!s.Rng.Chance(150)) continue;
                sim.ExecuteNow(new DeclareWarCommand
                {
                    CountryIndex = c.Index, Target = n,
                    Reason = "ai:border_tension relation=" + sim.Relation(c.Index, n) + " myPower=" + myArmy + " theirPower=" + ArmyPower(sim, n)
                        + (s.Countries[n].IsAI ? "" : " target_is_player")
                });
                return;
            }
            // relations slowly worsen with bigger neighbors (border tension) so wars can happen at all
            foreach (int n in neighbors) if (s.Rng.Chance(300)) sim.AddRelation(c.Index, n, -5);
        }

        /// <summary>Size of the attacking side if `attacker` declared war on `target`: itself plus every living ally (same rule as DeclareWarCommand).</summary>
        public static int AttackerSide(Simulation sim, int attacker, int target)
        {
            var side = new HashSet<int> { attacker };
            foreach (var al in sim.State.Alliances)
                if (al.Contains(attacker)) foreach (int m in al) if (m != target && sim.State.Countries[m].Alive) side.Add(m);
            return side.Count;
        }

        public static bool WouldAcceptPeace(Simulation sim, int country, int enemy)
        {
            WarState war = null;
            foreach (var w in sim.State.Wars)
                if ((w.Attackers.Contains(country) && w.Defenders.Contains(enemy)) || (w.Attackers.Contains(enemy) && w.Defenders.Contains(country))) { war = w; break; }
            if (war == null) return false;
            int days = DaysBetween(war.Started, sim.State.Date);
            long held = DiplomacySystem.HeldShare(sim, country);
            long enemyHeld = DiplomacySystem.HeldShare(sim, enemy);
            if (held < 700 && held < enemyHeld) return true;          // losing badly
            if (days > 365 && held >= enemyHeld - 100) return true;   // stalemate after a year
            if (sim.State.Countries[country].Stability < 200) return true;
            return false;
        }

        static int ArmyPower(Simulation sim, int country)
        {
            long p = 0;
            foreach (var u in sim.State.Units) if (u.Owner == country) { var st = Divisions.StatsOf(sim, u); p += Fx.Mul(st.Attack, Fx.Div(u.Strength, st.MaxStrength)); }
            return (int)(p / Fx.One) + 1;
        }

        static int DaysBetween(GameDate a, GameDate b)
        {
            return (b.Year - a.Year) * 365 + DayOfYear(b) - DayOfYear(a);
        }

        static int DayOfYear(GameDate d)
        {
            int n = d.Day;
            for (int m = 1; m < d.Month; m++) n += GameDate.DaysIn(m);
            return n;
        }
    }
}
